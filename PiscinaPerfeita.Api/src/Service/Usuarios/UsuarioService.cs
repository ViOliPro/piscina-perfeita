using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Helpers.Security;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository;
using PiscinaPerfeita.Api.Repository.Locais;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Repository.UsuariosLocal;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.Email;

namespace PiscinaPerfeita.Api.Service.Usuarios
{
    public class UsuarioService : IUsuarioService
    {
        // Digitada por quem não tem senha gravada (entra só com o Google).
        private const string ConfirmacaoExclusao = "EXCLUIR";

        private readonly IUsuarioRepository _usuariosRepository;
        private readonly IUsuarioLocalRepository _usuariosLocalRepository;
        private readonly ILocalRepository _locaisRepository;
        private readonly IAuthenticatedUser _user;
        private readonly IConfiguration _config;
        private readonly IEmailService _email;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IRefreshTokenRepository _refreshTokenRepository;
        private readonly IAuditService _audit;

        public UsuarioService(
            IUsuarioRepository usuariosRepository,
            IAuthenticatedUser user,
            IUsuarioLocalRepository usuariosLocalRepository,
            ILocalRepository locaisRepository,
            IConfiguration config,
            IEmailService email,
            IUnitOfWork unitOfWork,
            IRefreshTokenRepository refreshTokenRepository,
            IAuditService audit
        )
        {
            _usuariosRepository =
                usuariosRepository ?? throw new ArgumentNullException(nameof(usuariosRepository));
            _usuariosLocalRepository =
                usuariosLocalRepository
                ?? throw new ArgumentNullException(nameof(usuariosLocalRepository));
            _locaisRepository =
                locaisRepository ?? throw new ArgumentNullException(nameof(locaisRepository));
            _user = user ?? throw new ArgumentNullException(nameof(user));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _email = email ?? throw new ArgumentNullException(nameof(email));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _refreshTokenRepository =
                refreshTokenRepository
                ?? throw new ArgumentNullException(nameof(refreshTokenRepository));
            _audit = audit ?? throw new ArgumentNullException(nameof(audit));
        }

        public async Task<List<UsuarioResponseDto>> Show()
        {
            if (_user.IsSuperAdmin())
                return await _usuariosRepository.Show();

            // Restrito ao Local ativo do Administrador — evita vazamento
            // de usuários entre tenants.
            var localId = _user.GetLocalId();
            if (localId == Guid.Empty)
                throw new InvalidOperationException(
                    "Selecione um Local ativo para listar os usuários."
                );

            return await _usuariosRepository.FilterRoleUsuario(localId);
        }

        public async Task<UsuarioResponseDto> GetById(Guid id)
        {
            var usuarioDb = await _usuariosRepository.GetByIdDto(id);
            if (usuarioDb == null)
            {
                throw new KeyNotFoundException($"Usuario com id {id} não encontrado");
            }

            // Garante que o usuário buscado pertence ao mesmo tenant do
            // Administrador logado (evita IDOR entre Locais). Devolve 404
            // em vez de 403 para não confirmar a existência do usuário
            // fora do escopo do tenant atual — leitura não altera
            // privilégio, então não aplica a proteção do Administrador Pai.
            await GarantirUsuarioNoTenantAtual(id, protegerAdministradorPai: false);

            return usuarioDb;
        }

        public async Task<Usuario?> GetUsuarioByEmail(string email)
        {
            var usuarioDb = await _usuariosRepository.GetByEmail(email);
            if (usuarioDb == null)
            {
                return null;
            }

            return usuarioDb;
        }

        public async Task<UsuarioResponseDto> Create(UsuarioRequestDto dto)
        {
            // No convite, é a própria pessoa quem define a senha e aceita os
            // termos; por isso é o único caminho do Administrador.
            if (!_user.IsSuperAdmin())
                throw new PermissaoNegadaException(
                    "Somente o SuperAdmin pode criar uma conta com senha. Envie um convite para a pessoa se cadastrar."
                );

            var userByEmail = await _usuariosRepository.GetByEmail(dto.Email);
            if (userByEmail != null)
                throw new InvalidOperationException("Existe um usuario com o email cadastrado");

            // Criando um novo usuário com os dados fornecidos no DTO
            var newUsuario = CriarUsuario(dto);

            // Usuario e UsuarioLocal são duas chamadas de repositório
            // independentes (cada uma com seu próprio SaveChangesAsync) —
            // sem transação, uma falha na segunda deixava o Usuario já
            // commitado sozinho, sem nenhum vínculo com Local (órfão).
            await _unitOfWork.ExecuteAsync(async () =>
            {
                await _usuariosRepository.Create(newUsuario);
                await CriarUsuarioLocal(newUsuario, dto);
            });

            return new UsuarioResponseDto
            {
                Id = newUsuario.Id,
                Nome = newUsuario.Nome,
                Email = newUsuario.Email ?? string.Empty,
                Cpf = newUsuario.Cpf ?? string.Empty,
                Role = newUsuario.Role,
                CreatedAt = newUsuario.CreatedAt,
                LocalId = newUsuario.LocalId,
                Perfil = dto.Perfil ?? Perfil.Administrador,
            };
        }

        public async Task<UsuarioResponseDto> Update(Guid id, UsuarioRequestUpdateDto dto)
        {
            if (id == Guid.Empty)
            {
                throw new ArgumentException($"O id informado não pode ser vazio {nameof(id)} .");
            }

            var usuario = await _usuariosRepository.GetByIdDto(id);
            if (usuario == null)
            {
                throw new KeyNotFoundException($"Usuário com id {id} não encontrado.");
            }

            var getPassword = await _usuariosRepository.GetPasswordById(id);

            // Primeiro o tenant: alvo de outro Local dá 404. Uma negação antes
            // disso confirmaria que a conta existe.
            await GarantirUsuarioNoTenantAtual(id, protegerAdministradorPai: dto.Role.HasValue);

            if (usuario.Role == Role.SuperAdmin && !_user.IsSuperAdmin())
                throw new PermissaoNegadaException(
                    "Somente um SuperAdmin pode alterar a conta de outro SuperAdmin."
                );

            var usuarioLogado = await _user.GetCurrentUser();
            if (dto.Role.HasValue)
            {
                await ValidarPermissaoCadastro(
                    usuarioLogado,
                    new UsuarioRequestDto { Role = dto.Role.Value }
                );
            }

            // A conta vale para todos os Locais: quem troca o e-mail ou a senha
            // de outra pessoa consegue entrar como ela em Locais que não
            // administra.
            var podeTrocarCredenciais = _user.IsSuperAdmin() || id == _user.GetUserId();
            if (!podeTrocarCredenciais)
            {
                if (!string.IsNullOrEmpty(dto.SenhaHash))
                    throw new PermissaoNegadaException(
                        "Você não pode trocar a senha de outra pessoa. Peça que ela use \"Esqueci minha senha\" na tela de login."
                    );

                // O front reenvia o e-mail atual ao editar o nome; só a mudança
                // de fato é recusada.
                if (
                    !string.IsNullOrWhiteSpace(dto.Email)
                    && !dto.Email.Trim()
                        .Equals(usuario.Email?.Trim(), StringComparison.OrdinalIgnoreCase)
                )
                    throw new PermissaoNegadaException(
                        "Você não pode trocar o e-mail de outra pessoa. Só ela mesma, em \"Meu perfil\", ou um SuperAdmin pode fazer isso."
                    );
            }

            var roleMudou = dto.Role.HasValue && dto.Role.Value != usuario.Role;

            var usuarioDb = new Usuario
            {
                Id = id,
                Nome = !string.IsNullOrEmpty(dto.Nome) ? dto.Nome : usuario.Nome,
                Email =
                    podeTrocarCredenciais && !string.IsNullOrWhiteSpace(dto.Email)
                        ? dto.Email
                        : usuario.Email,
                SenhaHash = !string.IsNullOrEmpty(dto.SenhaHash)
                    ? BCrypt.Net.BCrypt.HashPassword(dto.SenhaHash)
                    : getPassword?.SenhaHash,
                Role = dto.Role ?? usuario.Role,
                SecurityStamp = roleMudou
                    ? Guid.NewGuid().ToString()
                    : (getPassword?.SecurityStamp ?? Guid.NewGuid().ToString()),
            };

            await _usuariosRepository.Update(id, usuarioDb);

            return new UsuarioResponseDto
            {
                Id = usuarioDb.Id,
                Nome = usuarioDb.Nome,
                Email = usuarioDb.Email,
                CreatedAt = usuario.CreatedAt,
                Role = usuarioDb.Role,
            };
        }

        // Usuário nunca é apagado fisicamente. O Administrador só tira o acesso
        // ao próprio Local; desativar a conta, que vale para todos os Locais, é
        // exclusivo do SuperAdmin.
        public async Task Delete(Guid id)
        {
            // Evita que o sistema fique sem nenhum SuperAdmin.
            if (_user.IsSuperAdmin() && id == _user.GetUserId())
                throw new InvalidOperationException(
                    "Você não pode desativar a própria conta. Peça a outro SuperAdmin."
                );

            var usuarioDb = await _usuariosRepository.GetById(id);
            if (usuarioDb == null)
            {
                throw new KeyNotFoundException($"Usuário com id {id} não encontrado.");
            }

            // Mesma proteção de tenant do GetById/Update. Excluir é sempre
            // uma ação sobre o vínculo, então aqui a proteção do
            // Administrador Pai vale sempre.
            await GarantirUsuarioNoTenantAtual(id, protegerAdministradorPai: true);

            if (_user.IsSuperAdmin())
                await DesativarConta(id);
            else
                await RemoverDoLocal(id, _user.GetLocalId());
        }

        // Exclusão pedida pela própria pessoa em "Meu perfil". O id vem do token,
        // e não há checagem de Local ativo: a conta vale para todos os Locais.
        public async Task ExcluirMinhaConta(ExcluirMinhaContaRequestDto dto)
        {
            var id = _user.GetUserId();

            var usuario = await _usuariosRepository.GetPasswordById(id);
            if (usuario == null)
                throw new KeyNotFoundException("Usuário não encontrado.");

            // Evita que o sistema fique sem nenhum SuperAdmin.
            if (_user.IsSuperAdmin() || usuario.Role == Role.SuperAdmin)
                throw new InvalidOperationException(
                    "Um SuperAdmin não pode excluir a própria conta. Peça a outro SuperAdmin."
                );

            GarantirNaoEhContaDemonstracao(usuario.Email);

            await ValidarConfirmacaoExclusao(id, usuario.SenhaHash, dto);

            await DesativarConta(id, pelaPropriaPessoa: true);
        }

        // A senha da conta de demonstração é pública (README): sem isto, qualquer
        // visitante poderia excluí-la ou trocar o e-mail e ficar com ela. O e-mail
        // vem sempre do banco; configuração vazia não protege nenhuma conta.
        private bool EhContaDemonstracao(string? emailGravado)
        {
            var emailDemonstracao = _config["ContaDemonstracao:Email"];

            return !string.IsNullOrWhiteSpace(emailDemonstracao)
                && string.Equals(
                    emailGravado?.Trim(),
                    emailDemonstracao.Trim(),
                    StringComparison.OrdinalIgnoreCase
                );
        }

        private void GarantirNaoEhContaDemonstracao(string? emailGravado)
        {
            if (EhContaDemonstracao(emailGravado))
                throw new PermissaoNegadaException(
                    "Esta é a conta de demonstração: o perfil não pode ser alterado nem excluído."
                );
        }

        // InvalidOperationException (400), e não 401: o front trata 401 como
        // sessão expirada.
        private async Task ValidarConfirmacaoExclusao(
            Guid id,
            string? senhaHash,
            ExcluirMinhaContaRequestDto dto
        )
        {
            if (string.IsNullOrWhiteSpace(senhaHash))
            {
                if (dto.Confirmacao?.Trim() != ConfirmacaoExclusao)
                    throw new InvalidOperationException(
                        $"Digite {ConfirmacaoExclusao} para confirmar a exclusão da conta."
                    );
                return;
            }

            if (string.IsNullOrEmpty(dto.Senha))
                throw new InvalidOperationException(
                    "Informe sua senha atual para excluir a conta."
                );

            if (!BCrypt.Net.BCrypt.Verify(dto.Senha, senhaHash))
            {
                await _audit.WriteAsync(
                    new AuditEntry
                    {
                        Action = AuditActions.UsuarioDeleteFailure,
                        EntityType = "Usuario",
                        EntityId = id,
                        Success = false,
                        Summary = "Senha incorreta ao tentar excluir a própria conta",
                    }
                );
                throw new InvalidOperationException("Senha incorreta.");
            }
        }

        // Precisa rodar dentro da transação da exclusão: a trava impede que dois
        // Administradores do mesmo Local se excluam ao mesmo tempo, cada um
        // contando com o outro.
        private async Task GarantirOutroAdministrador(Guid id)
        {
            await _usuariosLocalRepository.TravarLocaisAdministrados(id);

            var locais = await _usuariosLocalRepository.LocaisSemOutroAdministrador(id);
            if (locais.Count == 0)
                return;

            var emailSuporte = _config["Contato:EmailSuporte"];
            var contato = string.IsNullOrWhiteSpace(emailSuporte)
                ? "fale com o suporte"
                : $"fale com o suporte pelo e-mail {emailSuporte}";

            throw new InvalidOperationException(
                $"Você é a única pessoa com perfil Administrador em: {string.Join(", ", locais)}. Para excluir sua conta, {contato}."
            );
        }

        private async Task RemoverDoLocal(Guid id, Guid localId)
        {
            await _unitOfWork.ExecuteAsync(async () =>
            {
                await _usuariosLocalRepository.DeleteByUsuarioELocal(id, localId);
                // O perfil vem do JWT: sem a rotação, o token atual continuaria
                // dando acesso a este Local por até 1h.
                await _usuariosRepository.RotateSecurityStamp(id);
            });

            await _audit.WriteAsync(
                new AuditEntry
                {
                    Action = AuditActions.UsuarioRemoveLocal,
                    EntityType = "Usuario",
                    EntityId = id,
                    LocalId = localId,
                    Summary = "Acesso do usuário ao Local removido",
                }
            );
        }

        private async Task DesativarConta(Guid id, bool pelaPropriaPessoa = false)
        {
            try
            {
                await _unitOfWork.ExecuteAsync(async () =>
                {
                    if (pelaPropriaPessoa)
                        await GarantirOutroAdministrador(id);

                    // Antes de Anonimizar, que apaga o e-mail usado nesta busca.
                    await _usuariosRepository.ApagarConvitesRecebidos(id);
                    await _usuariosRepository.InvalidarConvitesEmitidos(id);
                    await _usuariosRepository.Anonimizar(id);
                    await _usuariosLocalRepository.DeleteAllByUsuario(id);
                    await _refreshTokenRepository.RevokeAllByUsuario(id);
                    await _usuariosRepository.InvalidarPasswordResetTokens(id);
                });
            }
            catch (KeyNotFoundException) when (pelaPropriaPessoa)
            {
                // Se a conexão cai logo após o commit, a transação é repetida e
                // não acha mais a conta. A exclusão já valeu: é sucesso, não 404.
                if (!await _usuariosRepository.EstaExcluido(id))
                    throw;
            }

            // Sem nome, e-mail ou CPF: a auditoria não pode guardar o que a
            // desativação acabou de apagar.
            await _audit.WriteAsync(
                new AuditEntry
                {
                    Action = AuditActions.UsuarioDelete,
                    EntityType = "Usuario",
                    EntityId = id,
                    Summary = pelaPropriaPessoa
                        ? "Conta excluída pela própria pessoa e anonimizada"
                        : "Conta de usuário desativada e anonimizada",
                }
            );
        }

        // Garante que o usuário-alvo (id) está vinculado, com vínculo ATIVO,
        // ao Local em que o Administrador logado está atuando no momento.
        // Quando protegerAdministradorPai=true, também bloqueia a ação se o
        // vínculo pertencer ao Administrador Pai (só o SuperAdmin pode
        // alterar privilégio/excluir esse vínculo). SuperAdmin sempre passa
        // sem restrição.
        private async Task GarantirUsuarioNoTenantAtual(
            Guid usuarioAlvoId,
            bool protegerAdministradorPai
        )
        {
            if (_user.IsSuperAdmin())
                return;

            // GetCurrentUser, e não GetLocalId: este lança 401 quando falta o
            // Local, e aqui o usuário está autenticado, só não pode agir (403).
            var usuarioLogado = await _user.GetCurrentUser();
            if (usuarioLogado.UserId == null)
                throw new UnauthorizedAccessException("Usuário não autenticado no sistema.");

            if (usuarioLogado.LocalId == null || usuarioLogado.LocalId == Guid.Empty)
                throw new PermissaoNegadaException(
                    "Selecione um Local ativo para gerenciar usuários."
                );

            var localAtivo = usuarioLogado.LocalId.Value;

            var vinculo = await _usuariosLocalRepository.Vinculo(usuarioAlvoId, localAtivo);

            // Não confirmamos a existência do usuário fora do tenant atual:
            // 404 igual ao caso de "não existe" (evita enumeração de Ids de
            // outros tenants).
            if (vinculo == null)
                throw new KeyNotFoundException($"Usuario com id {usuarioAlvoId} não encontrado");

            // Com vínculos duplicados, o encontrado acima pode não ser o do
            // Administrador Pai; por isso conferimos todos.
            if (
                protegerAdministradorPai
                && (
                    vinculo.EhAdministradorPai
                    || await _usuariosLocalRepository.EhAdministradorPaiNoLocal(
                        usuarioAlvoId,
                        localAtivo
                    )
                )
            )
                throw new PermissaoNegadaException(
                    "Somente o SuperAdmin pode alterar ou remover o Administrador responsável por este Local."
                );
        }

        private async Task ValidarPermissaoCadastro(
            CurrentUser usuarioLogado,
            UsuarioRequestDto dto
        )
        {
            // Somente um usuario com role SuperAdmin pode cadastrar outro usuario com role SuperAdmin
            if (usuarioLogado.Role != Role.SuperAdmin && dto.Role == Role.SuperAdmin)
                throw new InvalidOperationException(
                    "Você não tem permissão para esse cadastro, contate um administrador"
                );
        }

        private static Usuario CriarUsuario(UsuarioRequestDto dto)
        {
            return new Usuario
            {
                Nome = dto.Nome,
                Email = dto.Email,
                SenhaHash = BCrypt.Net.BCrypt.HashPassword(dto.SenhaHash),
                Role = dto.Role,
            };
        }

        private async Task CriarUsuarioLocal(Usuario usuarioCriado, UsuarioRequestDto dto)
        {
            // Um SuperAdmin cria cada entidade (Local, Usuário, etc.) de forma
            // independente e faz o vínculo entre elas depois — por isso o
            // UsuarioLocal nasce "pendente" (LocalId nulo), a menos que o
            // SuperAdmin já informe um LocalId de propósito no cadastro.
            // Isso vale mesmo que o SuperAdmin esteja no momento com um Local
            // ativo (trocado via SwitchLocal): ele administra TODOS os
            // locais, então não deve herdar automaticamente o local em que
            // está navegando no momento.
            if (dto.LocalId.HasValue)
                await GarantirLocalExiste(dto.LocalId.Value);

            var perfilAtribuido = dto.Perfil ?? Perfil.Administrador;
            var novoUsuarioLocal = new UsuarioLocal
            {
                UsuarioId = usuarioCriado.Id,
                LocalId = dto.LocalId ?? null,
                Perfil = perfilAtribuido,
                // O SuperAdmin pode "criar um Local e vinculá-lo
                // diretamente a um Administrador" (regra de negócio) —
                // quando isso acontece já no cadastro (LocalId + Perfil
                // Administrador informados juntos), esse vínculo nasce
                // como o Administrador Pai daquele Local.
                EhAdministradorPai =
                    dto.LocalId.HasValue && perfilAtribuido == Perfil.Administrador,
            };

            await _usuariosLocalRepository.Create(novoUsuarioLocal);
        }

        private async Task GarantirLocalExiste(Guid localId)
        {
            var local = await _locaisRepository.GetById(localId);
            if (local == null)
                throw new KeyNotFoundException($"Local com id {localId} não encontrado.");
        }

        // Listar dados do perfil logado
        public async Task<UsuarioResponseDto?> GetMeuPerfil()
        {
            var usuarioLogado = await _user.GetCurrentUser();
            if (usuarioLogado == null)
                return null;

            var userId = usuarioLogado.UserId;
            if (userId == null)
                return null;

            var usuarioDb = await _usuariosRepository.GetById(userId.Value);

            if (usuarioDb == null)
                return null;

            // GetById não carrega a senha.
            var comSenha = await _usuariosRepository.GetPasswordById(userId.Value);

            return new UsuarioResponseDto
            {
                Id = usuarioDb.Id,
                Nome = usuarioDb.Nome,
                Email = usuarioDb.Email ?? string.Empty,
                Cpf = usuarioDb.Cpf ?? string.Empty,
                Role = usuarioDb.Role,
                CreatedAt = usuarioDb.CreatedAt,
                LocalId = usuarioDb.LocalId,
                PossuiSenha = !string.IsNullOrWhiteSpace(comSenha?.SenhaHash),
                ContaDemonstracao = EhContaDemonstracao(usuarioDb.Email),
            };
        }

        // Atualizar dados do perfil logado
        public async Task<UsuarioResponseDto> UpdateMyProfileAsync(UsuarioRequestUpdateDto dto)
        {
            var usuarioLogado = await _user.GetCurrentUser();
            if (usuarioLogado == null)
                throw new KeyNotFoundException("Usuário não encontrado.");

            var userId = usuarioLogado.UserId;
            if (userId == null)
                throw new KeyNotFoundException("ID do usuário não encontrado.");

            var usuarioDb = await _usuariosRepository.GetById(userId.Value);
            if (usuarioDb == null)
                throw new KeyNotFoundException("Usuário não encontrado.");

            GarantirNaoEhContaDemonstracao(usuarioDb.Email);

            if (!string.IsNullOrEmpty(dto.Email))
            {
                var emailJaExiste = await _usuariosRepository.GetByEmail(dto.Email);
                if (emailJaExiste != null && emailJaExiste.Id != usuarioDb.Id)
                    throw new InvalidOperationException(
                        "Já existe um usuário com este e-mail cadastrado."
                    );
            }

            if (
                !string.IsNullOrWhiteSpace(dto.Email)
                && !dto.Email.Equals(usuarioDb.Email, StringComparison.OrdinalIgnoreCase)
            )
            {
                usuarioDb.SecurityStamp = Guid.NewGuid().ToString(); // Atualiza o SecurityStamp para invalidar tokens antigos
            }

            // O repositório grava SenhaHash sempre, e GetById não o carrega: sem
            // buscar a senha atual, salvar o perfil a apagaria. Fica nula em
            // conta que só entra com o Google.
            var senhaAtual = await _usuariosRepository.GetPasswordById(userId.Value);

            // Atualizar os dados do usuário
            var newUsuario = new Usuario
            {
                Nome = !string.IsNullOrEmpty(dto.Nome) ? dto.Nome : usuarioDb.Nome,
                Email = !string.IsNullOrEmpty(dto.Email) ? dto.Email : usuarioDb.Email,
                Cpf = usuarioDb.Cpf,
                SenhaHash = senhaAtual?.SenhaHash,
                Role = usuarioDb.Role, // O usuário não pode alterar sua própria role
                SecurityStamp = usuarioDb.SecurityStamp, // Mantém o SecurityStamp atual, a menos que o e-mail seja alterado
            };

            await _usuariosRepository.Update(userId.Value, newUsuario);

            return new UsuarioResponseDto
            {
                Id = usuarioDb.Id,
                Nome = newUsuario.Nome,
                Email = newUsuario.Email ?? string.Empty,
                Cpf = usuarioDb.Cpf ?? string.Empty,
                LocalId = usuarioDb.LocalId,
            };
        }

        public async Task<string?> PasswordResetToken(string email)
        {
            var usuario = await _usuariosRepository.GetByEmail(email);
            if (usuario == null)
                throw new KeyNotFoundException($"Usuário com email {email} não encontrado.");

            var tokenBytes = RandomNumberGenerator.GetBytes(32);
            var token = Convert
                .ToBase64String(tokenBytes)
                .Replace("+", "-")
                .Replace("/", "_")
                .TrimEnd('='); // base64url

            var resetToken = new PasswordResetToken
            {
                Id = Guid.NewGuid(),
                UsuarioId = usuario.Id,
                TokenHash = TokenHasher.Hash(token),
                ExpiraEm = DateTime.UtcNow.AddHours(1),
            };

            await _usuariosRepository.PasswordResetToken(resetToken);

            var link = $"{_config["Frontend:BaseUrl"]}/redefinir-senha?token={token}";

            return link;
        }

        public async Task UpdatePasswordResetToken(RedefinirSenhaRequestDto data)
        {
            var hash = TokenHasher.Hash(data.Token);

            var resetToken = await _usuariosRepository.GetPasswordResetToken(hash);

            // Token inválido/expirado/já usado deve falhar explicitamente,
            // não seguir adiante silenciosamente.
            if (
                resetToken is null
                || resetToken.UsadoEm is not null
                || resetToken.ExpiraEm < DateTime.UtcNow
            )
                throw new InvalidOperationException("Link inválido ou expirado.");

            if (!ValidarForcaSenha(data.NovaSenha, out var motivo))
                throw new InvalidOperationException($"Senha inválida: {motivo}");

            resetToken.Usuario.SenhaHash = BCrypt.Net.BCrypt.HashPassword(data.NovaSenha);
            resetToken.Usuario.SecurityStamp = Guid.NewGuid().ToString(); // Atualiza o SecurityStamp para invalidar tokens antigos
            resetToken.UsadoEm = DateTime.UtcNow;

            // Duas escritas independentes — sem transação, se a segunda
            // falhar depois que a senha já mudou, o token de reset fica
            // sem ser marcado como usado e continua válido pra reuso.
            await _unitOfWork.ExecuteAsync(async () =>
            {
                await _usuariosRepository.Update(resetToken.Usuario.Id, resetToken.Usuario);
                await _usuariosRepository.UpdatePasswordResetToken(resetToken);
            });
        }

        public async Task EsqueciSenha(EsqueciSenhaRequestDto dto)
        {
            var usuario = await _usuariosRepository.GetByEmail(dto.Email);
            if (usuario is null)
                return;

            var linkPasswordResetToken = await PasswordResetToken(usuario.Email);

            await _email.EnviarRedefinicaoSenhaAsync(
                usuario.Email,
                usuario.Nome,
                linkPasswordResetToken
            );
        }

        public async Task<PasswordResetToken?> GetPasswordResetTokenByHash(string tokenHash)
        {
            var token = await _usuariosRepository.GetPasswordResetToken(tokenHash);
            return token;
        }

        public async Task<ConviteResponseDto> CriarConvite(ConviteRequestDto dto)
        {
            var existente = await _usuariosRepository.GetByEmail(dto.Email);
            if (existente != null)
                throw new InvalidOperationException("Já existe um usuário com este e-mail.");

            var usuarioLogado = await _user.GetCurrentUser();

            // Só um SuperAdmin pode convidar outro SuperAdmin.
            if (usuarioLogado.Role != Role.SuperAdmin && dto.Role == Role.SuperAdmin)
                throw new InvalidOperationException(
                    "Você não tem permissão para esse convite, contate um administrador"
                );

            Guid? localId;
            Perfil perfilAtribuido;
            var criadoPorSuperAdmin = usuarioLogado.Role == Role.SuperAdmin;

            if (criadoPorSuperAdmin)
            {
                // Mesma regra de CriarUsuarioLocal: o SuperAdmin decide
                // livremente. LocalId pode ficar em aberto — o convidado
                // vira Administrador sem Local e, ao aceitar o convite e
                // logar, cai no fluxo de criar o primeiro Local (PrimeiroLocal.jsx).
                if (dto.LocalId.HasValue)
                    await GarantirLocalExiste(dto.LocalId.Value);

                localId = dto.LocalId;
                perfilAtribuido = dto.Perfil ?? Perfil.Administrador;
            }
            else
            {
                // Um Administrador só convida gente pro seu próprio Local —
                // nunca aceita um LocalId arbitrário vindo do request (evita
                // vazamento entre tenants).
                if (usuarioLogado.LocalId == null)
                    throw new InvalidOperationException(
                        "Você precisa estar vinculado a um Local para convidar usuários."
                    );

                localId = usuarioLogado.LocalId;
                perfilAtribuido = dto.Perfil ?? Perfil.Visualizador;
            }

            var tokenBytes = RandomNumberGenerator.GetBytes(32);
            var token = Convert
                .ToBase64String(tokenBytes)
                .Replace("+", "-")
                .Replace("/", "_")
                .TrimEnd('=');

            var convite = new ConviteToken
            {
                Id = Guid.NewGuid(),
                Email = dto.Email,
                Role = dto.Role,
                Perfil = perfilAtribuido,
                LocalId = localId,
                CriadoPorId = usuarioLogado.UserId ?? Guid.Empty,
                CriadoPorSuperAdmin = criadoPorSuperAdmin,
                TokenHash = TokenHasher.Hash(token),
                ExpiraEm = DateTime.UtcNow.AddHours(48),
            };

            await _usuariosRepository.CriarConvite(convite);

            var link = $"{_config["Frontend:BaseUrl"]}/completar-cadastro?token={token}";

            // Diferente do "esqueci senha" (onde escondemos falha de e-mail
            // por segurança, pra não confirmar quais e-mails existem), aqui
            // é uma ação explícita do Admin — faz sentido ele saber que o
            // e-mail não saiu, então deixamos a exceção subir pro controller.
            await _email.EnviarConviteAsync(dto.Email, link);

            return new ConviteResponseDto { Email = dto.Email, ExpiraEm = convite.ExpiraEm };
        }

        public async Task CompletarConvite(CompletarConviteRequestDto dto)
        {
            var hash = TokenHasher.Hash(dto.Token);
            var convite = await _usuariosRepository.GetConviteByHash(hash);

            if (
                convite is null
                || convite.UsadoEm is not null
                || convite.ExpiraEm < DateTime.UtcNow
            )
                throw new InvalidOperationException("Convite inválido ou expirado.");

            // Alguém pode ter se cadastrado com este e-mail por outro caminho
            // entre o convite ser criado e ser aceito — checagem de corrida.
            var existente = await _usuariosRepository.GetByEmail(convite.Email);
            if (existente != null)
                throw new InvalidOperationException("Já existe um usuário com este e-mail.");

            if (!ValidarForcaSenha(dto.Senha, out var motivo))
                throw new InvalidOperationException($"Senha inválida: {motivo}");

            if (!dto.AceiteTermos)
                throw new InvalidOperationException(
                    "É necessário aceitar os Termos de Uso e a Política de Privacidade para concluir o cadastro."
                );

            var novoUsuario = new Usuario
            {
                Nome = dto.Nome,
                Email = convite.Email,
                SenhaHash = BCrypt.Net.BCrypt.HashPassword(dto.Senha),
                Role = convite.Role,
                TermosAceitosVersao = LegalConstants.VersaoTermosAtual,
                TermosAceitosEm = DateTimeOffset.UtcNow,
            };

            // Três escritas independentes em sequência — sem transação, uma
            // falha no meio do caminho deixa o Usuario órfão (sem
            // UsuarioLocal) e/ou o convite sem ser marcado como usado
            // (permitindo reaproveitar o mesmo link depois).
            await _unitOfWork.ExecuteAsync(async () =>
            {
                await _usuariosRepository.Create(novoUsuario);

                var usuarioLocal = new UsuarioLocal
                {
                    UsuarioId = novoUsuario.Id,
                    LocalId = convite.LocalId,
                    Perfil = convite.Perfil,
                    // Só reproduz Administrador Pai quando o convite (a) veio de
                    // um SuperAdmin e (b) já tinha LocalId + Perfil Administrador
                    // definidos juntos — mesma condição de CriarUsuarioLocal.
                    EhAdministradorPai =
                        convite.CriadoPorSuperAdmin
                        && convite.LocalId.HasValue
                        && convite.Perfil == Perfil.Administrador,
                };

                await _usuariosLocalRepository.Create(usuarioLocal);

                convite.UsadoEm = DateTime.UtcNow;
                await _usuariosRepository.UpdateConvite(convite);
            });
        }

        // Usado pelo gate de aceite pós-login, para contas que existiam antes
        // desse recurso (ex.: usuário seed) e por isso nunca passaram pelo
        // fluxo de convite/CompletarConvite, onde o aceite normalmente é
        // registrado.
        public Task AceitarTermos(Guid usuarioId) =>
            _usuariosRepository.AceitarTermos(usuarioId, LegalConstants.VersaoTermosAtual);

        private static bool ValidarForcaSenha(string senha, out string motivo)
        {
            if (senha.Length < 8)
            {
                motivo = "A senha precisa ter ao menos 8 caracteres.";
                return false;
            }
            if (!senha.Any(char.IsUpper))
            {
                motivo = "A senha precisa de uma letra maiúscula.";
                return false;
            }
            if (!senha.Any(char.IsDigit))
            {
                motivo = "A senha precisa de um número.";
                return false;
            }
            motivo = "";
            return true;
        }

        public async Task<Usuario?> ObterOuVincularPorEmailGoogleAsync(string email)
        {
            var usuarioExistente = await _usuariosRepository.GetByEmail(email);
            if (usuarioExistente is null)
                return null;

            if (!usuarioExistente.LoginGoogle)
                await _usuariosRepository.MarcarLoginGoogle(usuarioExistente.Id);

            return usuarioExistente;
        }

        public async Task<bool> ExisteConviteAtivoAsync(string email)
        {
            var convite = await _usuariosRepository.GetConviteAtivoByEmail(email);
            return convite is not null;
        }

        public async Task<Usuario?> CompletarConviteGoogleAsync(
            string email,
            string nome,
            bool aceiteTermos
        )
        {
            // Corrida: o usuário pode ter completado o cadastro por outro caminho
            // (link do convite por e-mail) entre a checagem em AutenticarAsync e
            // esta chamada — trata como login normal em vez de duplicar conta.
            // Não exige aceite aqui: quem já tem conta já aceitou antes.
            var usuarioExistente = await _usuariosRepository.GetByEmail(email);
            if (usuarioExistente != null)
            {
                if (!usuarioExistente.LoginGoogle)
                    await _usuariosRepository.MarcarLoginGoogle(usuarioExistente.Id);

                return usuarioExistente;
            }

            if (!aceiteTermos)
                throw new InvalidOperationException(
                    "É necessário aceitar os Termos de Uso e a Política de Privacidade para concluir o cadastro."
                );

            var convite = await _usuariosRepository.GetConviteAtivoByEmail(email);
            if (convite is null)
                return null; // convite expirou/foi usado nesse intervalo

            var novoUsuario = new Usuario
            {
                Nome = nome,
                Email = email,
                SenhaHash = null,
                LoginGoogle = true,
                Role = convite.Role,
                SecurityStamp = Guid.NewGuid().ToString(),
                TermosAceitosVersao = LegalConstants.VersaoTermosAtual,
                TermosAceitosEm = DateTimeOffset.UtcNow,
            };

            // Mesmo gap do CompletarConvite por e-mail: três escritas em
            // sequência sem transação.
            await _unitOfWork.ExecuteAsync(async () =>
            {
                await _usuariosRepository.Create(novoUsuario);

                var usuarioLocal = new UsuarioLocal
                {
                    UsuarioId = novoUsuario.Id,
                    LocalId = convite.LocalId,
                    Perfil = convite.Perfil,
                    EhAdministradorPai =
                        convite.CriadoPorSuperAdmin
                        && convite.LocalId.HasValue
                        && convite.Perfil == Perfil.Administrador,
                };

                await _usuariosLocalRepository.Create(usuarioLocal);

                convite.UsadoEm = DateTime.UtcNow;
                await _usuariosRepository.UpdateConvite(convite);
            });

            return novoUsuario;
        }
    }
}
