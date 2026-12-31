using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository;
using PiscinaPerfeita.Api.Repository.Locais;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Repository.UsuariosLocal;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.Email;
using PiscinaPerfeita.Api.Service.Usuarios;
using PiscinaPerfeita.Api.Tests.Data;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Usuarios;

// Service, repositórios e AuthenticatedUser reais sobre SQLite em memória. A espera de uma
// transação pela outra só existe no PostgreSQL e não é coberta aqui; a ordem entre a trava
// e a contagem está em UsuarioServiceDeleteTests.
public sealed class UsuarioServiceExcluirMinhaContaTests : IDisposable
{
    private const string Nome = "Fulano de Teste";
    private const string Email = "fulano@example.com";
    private const string Cpf = "00000000191";
    private const string Senha = "SenhaDeTeste1";
    private const string SenhaErrada = "OutraSenha1";
    private const string Stamp = "stamp-original";
    private const string LocalAtivo = "Condomínio Ativo";
    private const string OutroLocal = "Clube Vizinho";
    private static readonly DateTimeOffset Data = new(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);

    // Custo mínimo do BCrypt: o que se testa é a comparação, não a força do hash.
    private static readonly string SenhaHash = BCrypt.Net.BCrypt.HashPassword(Senha, 4);

    private readonly Guid _localAtivo = Guid.NewGuid();
    private readonly Guid _outroLocal = Guid.NewGuid();
    private readonly BancoSqlite _banco;
    private readonly PiscinaPerfeitaContext _contexto;
    private readonly List<AuditEntry> _auditorias = [];

    public UsuarioServiceExcluirMinhaContaTests()
    {
        _banco = new BancoSqlite(_localAtivo);
        _contexto = _banco.NovoContexto();
        Gravar(
            new Local { Id = _localAtivo, Nome = LocalAtivo },
            new Local { Id = _outroLocal, Nome = OutroLocal }
        );
    }

    public void Dispose()
    {
        _contexto.Dispose();
        _banco.Dispose();
    }

    private void Gravar(params object[] entidades)
    {
        using var contexto = _banco.NovoContexto();
        contexto.AddRange(entidades);
        contexto.SaveChanges();
    }

    // Conta com uma sessão aberta e um convite recebido.
    private Guid GravarConta(
        string? senhaHash = null,
        bool semSenha = false,
        Role role = Role.Usuario,
        string? email = Email,
        bool excluida = false
    )
    {
        var id = Guid.NewGuid();
        Gravar(
            new Usuario
            {
                Id = id,
                Nome = Nome,
                Email = email,
                Cpf = Cpf,
                SenhaHash = semSenha ? senhaHash : SenhaHash,
                LoginGoogle = semSenha,
                Role = role,
                SecurityStamp = Stamp,
                ExcluidoEm = excluida ? Data : null,
            },
            new RefreshToken
            {
                Id = Guid.NewGuid(),
                UsuarioId = id,
                TokenHash = $"sessao-{id}",
                ExpiraEm = Data.UtcDateTime,
            },
            new ConviteToken
            {
                Id = Guid.NewGuid(),
                Email = email ?? "sem-conta@example.com",
                CriadoPorId = Guid.NewGuid(),
                TokenHash = $"convite-{id}",
                ExpiraEm = Data.UtcDateTime,
            }
        );
        return id;
    }

    private void Vincular(
        Guid usuarioId,
        Guid? localId,
        Perfil perfil = Perfil.Administrador,
        bool ativo = true
    ) =>
        Gravar(
            new UsuarioLocal
            {
                Id = Guid.NewGuid(),
                UsuarioId = usuarioId,
                LocalId = localId,
                Perfil = perfil,
                Ativo = ativo,
            }
        );

    // Mesmas claims do TokenService. O contexto usa o mesmo Local ativo do token.
    private AuthenticatedUser Autenticar(
        Guid id,
        Role role = Role.Usuario,
        Perfil perfil = Perfil.Administrador,
        bool comLocal = true
    )
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity(
                    [
                        new Claim(ClaimTypes.NameIdentifier, id.ToString()),
                        new Claim(ClaimTypes.Role, role.ToString()),
                        new Claim("local_id", comLocal ? _localAtivo.ToString() : string.Empty),
                        new Claim("perfil", perfil.ToString()),
                    ],
                    "teste"
                )
            ),
        };
        var accessor = new Mock<IHttpContextAccessor>();
        accessor.SetupGet(a => a.HttpContext).Returns(http);

        if (!comLocal)
            _banco.User.Setup(u => u.GetLocalId()).Throws(new UnauthorizedAccessException());

        return new AuthenticatedUser(accessor.Object);
    }

    private UsuarioService CriarService(
        IAuthenticatedUser user,
        IUnitOfWork? unitOfWork = null,
        string? emailSuporte = null,
        string? emailDemonstracao = null
    )
    {
        var audit = new Mock<IAuditService>();
        audit
            .Setup(a => a.WriteAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AuditEntry entry, CancellationToken _) => _auditorias.Add(entry))
            .Returns(Task.CompletedTask);

        return new UsuarioService(
            new UsuarioRepository(_contexto),
            user,
            new UsuarioLocalRepository(_contexto),
            new LocalRepository(_contexto),
            new ConfigurationBuilder()
                .AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Contato:EmailSuporte"] = emailSuporte,
                        ["ContaDemonstracao:Email"] = emailDemonstracao,
                    }
                )
                .Build(),
            new Mock<IEmailService>().Object,
            unitOfWork ?? new UnitOfWork(_contexto),
            new RefreshTokenRepository(_contexto),
            audit.Object
        );
    }

    private static ExcluirMinhaContaRequestDto ComSenha(string? senha = Senha) =>
        new() { Senha = senha };

    // Tudo o que a exclusão poderia alterar, em texto, para comparar antes e depois.
    private async Task<string> Retrato()
    {
        await using var contexto = _banco.NovoContexto();
        var usuarios = await contexto
            .Usuarios.OrderBy(u => u.Id)
            .Select(u => new
            {
                u.Id,
                u.Nome,
                u.Email,
                u.Cpf,
                u.SenhaHash,
                u.LoginGoogle,
                u.SecurityStamp,
                u.ExcluidoEm,
            })
            .ToListAsync();
        var vinculos = await contexto
            .UsuariosLocal.OrderBy(v => v.Id)
            .Select(v => new { v.Id, v.UsuarioId, v.LocalId, v.Perfil, v.Ativo })
            .ToListAsync();
        var sessoes = await contexto
            .RefreshTokens.OrderBy(t => t.Id)
            .Select(t => new { t.Id, t.RevogadoEm })
            .ToListAsync();
        var convites = await contexto
            .ConviteTokens.OrderBy(c => c.Id)
            .Select(c => new { c.Id, c.UsadoEm })
            .ToListAsync();
        return JsonSerializer.Serialize(new { usuarios, vinculos, sessoes, convites });
    }

    private async Task<InvalidOperationException> VerificarRecusaSemAlterar(
        UsuarioService service,
        ExcluirMinhaContaRequestDto dto
    )
    {
        var antes = await Retrato();

        var erro = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.ExcluirMinhaConta(dto)
        );

        Assert.Equal(antes, await Retrato());
        Assert.DoesNotContain(_auditorias, a => a.Action == AuditActions.UsuarioDelete);
        return erro;
    }

    private async Task<bool> EstaExcluida(Guid id)
    {
        await using var contexto = _banco.NovoContexto();
        return await contexto.Usuarios.AnyAsync(u => u.Id == id && u.ExcluidoEm != null);
    }

    private static void VerificarSemDadosPessoais(AuditEntry entry)
    {
        var texto = JsonSerializer.Serialize(entry);
        foreach (var dado in new[] { Nome, Email, Cpf, Senha, SenhaErrada })
            Assert.DoesNotContain(dado, texto);
    }

    // Confirmação

    [Fact]
    public async Task ExcluirMinhaConta_SenhaCorreta_ExcluiAConta()
    {
        var id = GravarConta();

        await CriarService(Autenticar(id)).ExcluirMinhaConta(ComSenha());

        Assert.True(await EstaExcluida(id));
    }

    [Fact]
    public async Task ExcluirMinhaConta_SenhaErrada_RecusaEAuditaFalhaSemDadosPessoais()
    {
        var id = GravarConta();

        await VerificarRecusaSemAlterar(CriarService(Autenticar(id)), ComSenha(SenhaErrada));

        var entry = Assert.Single(_auditorias);
        Assert.Equal("Usuario.DeleteFailure", entry.Action);
        Assert.False(entry.Success);
        Assert.Equal(id, entry.EntityId);
        VerificarSemDadosPessoais(entry);
    }

    // Conta com senha: só a senha vale. Campo vazio é erro de preenchimento, não tentativa.
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(null, "EXCLUIR")]
    [InlineData("", "EXCLUIR")]
    public async Task ExcluirMinhaConta_ContaComSenhaSemInformarSenha_RecusaSemAuditar(
        string? senha,
        string? confirmacao
    )
    {
        var id = GravarConta();

        await VerificarRecusaSemAlterar(
            CriarService(Autenticar(id)),
            new() { Senha = senha, Confirmacao = confirmacao }
        );

        Assert.Empty(_auditorias);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task ExcluirMinhaConta_ContaSemSenhaComExcluir_ExcluiAConta(string? senhaHash)
    {
        var id = GravarConta(senhaHash, semSenha: true);

        await CriarService(Autenticar(id)).ExcluirMinhaConta(new() { Confirmacao = "EXCLUIR" });

        Assert.True(await EstaExcluida(id));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "")]
    [InlineData(null, "excluir")]
    [InlineData(Senha, null)]
    public async Task ExcluirMinhaConta_ContaSemSenhaSemExcluir_RecusaSemAuditar(
        string? senha,
        string? confirmacao
    )
    {
        var id = GravarConta(semSenha: true);

        await VerificarRecusaSemAlterar(
            CriarService(Autenticar(id)),
            new() { Senha = senha, Confirmacao = confirmacao }
        );

        Assert.Empty(_auditorias);
    }

    // Quem pode

    // O papel do token e o do banco podem divergir: basta um deles ser SuperAdmin.
    [Theory]
    [InlineData(Role.SuperAdmin, Role.Usuario)]
    [InlineData(Role.Usuario, Role.SuperAdmin)]
    public async Task ExcluirMinhaConta_SuperAdminNaClaimOuNoBanco_Recusa(Role claim, Role banco)
    {
        var id = GravarConta(role: banco);

        var erro = await VerificarRecusaSemAlterar(
            CriarService(Autenticar(id, claim)),
            ComSenha()
        );

        Assert.Contains("SuperAdmin", erro.Message);
    }

    [Theory]
    [InlineData(Perfil.Operador)]
    [InlineData(Perfil.Visualizador)]
    public async Task ExcluirMinhaConta_PerfilSemGestao_ExcluiAConta(Perfil perfil)
    {
        var id = GravarConta();
        Vincular(id, _localAtivo, perfil);

        await CriarService(Autenticar(id, perfil: perfil)).ExcluirMinhaConta(ComSenha());

        Assert.True(await EstaExcluida(id));
    }

    // Administrador é o perfil padrão de quem ainda não tem Local.
    [Fact]
    public async Task ExcluirMinhaConta_VinculoSemLocal_ExcluiAConta()
    {
        var id = GravarConta();
        Vincular(id, localId: null);

        await CriarService(Autenticar(id, comLocal: false)).ExcluirMinhaConta(ComSenha());

        Assert.True(await EstaExcluida(id));
    }

    [Fact]
    public async Task ExcluirMinhaConta_OutraContaNoMesmoLocal_AlteraSoADoUsuarioAutenticado()
    {
        var id = GravarConta();
        var outra = GravarConta(email: "outra@example.com");
        Vincular(id, _localAtivo);
        Vincular(outra, _localAtivo);

        await CriarService(Autenticar(id)).ExcluirMinhaConta(ComSenha());

        await using var contexto = _banco.NovoContexto();
        Assert.True(await EstaExcluida(id));
        var intacta = await contexto.Usuarios.SingleAsync(u => u.Id == outra);
        Assert.Null(intacta.ExcluidoEm);
        Assert.Equal("outra@example.com", intacta.Email);
        Assert.Equal(Stamp, intacta.SecurityStamp);
        Assert.Equal(outra, (await contexto.UsuariosLocal.SingleAsync()).UsuarioId);
        Assert.Null((await contexto.RefreshTokens.SingleAsync(t => t.UsuarioId == outra)).RevogadoEm);
    }

    // O corpo não pode escolher a conta.
    [Fact]
    public void ExcluirMinhaContaRequestDto_Propriedades_SaoSoSenhaEConfirmacao()
    {
        var nomes = typeof(ExcluirMinhaContaRequestDto).GetProperties().Select(p => p.Name);

        Assert.Equal(["Confirmacao", "Senha"], nomes.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ExcluirMinhaConta_ContaInexistente_LancaKeyNotFoundException()
    {
        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => CriarService(Autenticar(Guid.NewGuid())).ExcluirMinhaConta(ComSenha())
        );

        Assert.Empty(_auditorias);
    }

    // Único Administrador

    public enum Colega
    {
        Nenhum,
        VinculoInativo,
        ContaExcluida,
        Operador,
        SoEmOutroLocal,
    }

    [Theory]
    [InlineData(Colega.Nenhum)]
    [InlineData(Colega.VinculoInativo)]
    [InlineData(Colega.ContaExcluida)]
    [InlineData(Colega.Operador)]
    [InlineData(Colega.SoEmOutroLocal)]
    public async Task ExcluirMinhaConta_SemOutroAdministradorValido_RecusaComNomeDoLocal(
        Colega colega
    )
    {
        var id = GravarConta();
        Vincular(id, _localAtivo);
        if (colega != Colega.Nenhum)
            Vincular(
                GravarConta(email: "colega@example.com", excluida: colega == Colega.ContaExcluida),
                colega == Colega.SoEmOutroLocal ? _outroLocal : _localAtivo,
                colega == Colega.Operador ? Perfil.Operador : Perfil.Administrador,
                ativo: colega != Colega.VinculoInativo
            );

        var erro = await VerificarRecusaSemAlterar(CriarService(Autenticar(id)), ComSenha());

        Assert.Contains(LocalAtivo, erro.Message);
        Assert.DoesNotContain(OutroLocal, erro.Message);
    }

    [Fact]
    public async Task ExcluirMinhaConta_VinculoProprioDuplicado_NaoContaComoSubstituto()
    {
        var id = GravarConta();
        Vincular(id, _localAtivo);
        Vincular(id, _localAtivo);

        var erro = await VerificarRecusaSemAlterar(CriarService(Autenticar(id)), ComSenha());

        Assert.Contains(LocalAtivo, erro.Message);
    }

    [Fact]
    public async Task ExcluirMinhaConta_UnicoAdministradorEmLocalNaoAtivo_RecusaComNomeDoLocal()
    {
        var id = GravarConta();
        Vincular(id, _localAtivo, Perfil.Operador);
        Vincular(id, _outroLocal);

        var erro = await VerificarRecusaSemAlterar(
            CriarService(Autenticar(id, perfil: Perfil.Operador)),
            ComSenha()
        );

        Assert.Contains(OutroLocal, erro.Message);
        Assert.DoesNotContain(LocalAtivo, erro.Message);
    }

    [Fact]
    public async Task ExcluirMinhaConta_DoisLocaisESubstitutoSoEmUm_RecusaCitandoOOutro()
    {
        var id = GravarConta();
        Vincular(id, _localAtivo);
        Vincular(id, _outroLocal);
        Vincular(GravarConta(email: "colega@example.com"), _localAtivo);

        var erro = await VerificarRecusaSemAlterar(CriarService(Autenticar(id)), ComSenha());

        Assert.Contains(OutroLocal, erro.Message);
        Assert.DoesNotContain(LocalAtivo, erro.Message);
    }

    [Fact]
    public async Task ExcluirMinhaConta_OutroAdministradorAtivo_ExcluiAConta()
    {
        var id = GravarConta();
        Vincular(id, _localAtivo);
        Vincular(GravarConta(email: "colega@example.com"), _localAtivo);

        await CriarService(Autenticar(id)).ExcluirMinhaConta(ComSenha());

        Assert.True(await EstaExcluida(id));
    }

    [Theory]
    [InlineData("suporte@example.com", "suporte@example.com")]
    [InlineData(null, "fale com o suporte.")]
    public async Task ExcluirMinhaConta_UnicoAdministrador_IndicaOContatoConfigurado(
        string? emailSuporte,
        string esperado
    )
    {
        var id = GravarConta();
        Vincular(id, _localAtivo);

        var erro = await VerificarRecusaSemAlterar(
            CriarService(Autenticar(id), emailSuporte: emailSuporte),
            ComSenha()
        );

        Assert.Contains(esperado, erro.Message);
    }

    // Efeito

    [Fact]
    public async Task ExcluirMinhaConta_Sucesso_AnonimizaRemoveAcessosEMantemHistorico()
    {
        var id = GravarConta();
        Vincular(id, _localAtivo, Perfil.Operador);
        Vincular(id, _outroLocal, Perfil.Visualizador);
        var piscina = new Piscina
        {
            Id = Guid.NewGuid(),
            LocalId = _localAtivo,
            UsuarioId = id,
            Nome = "Piscina adulto",
        };
        Gravar(piscina);

        await CriarService(Autenticar(id)).ExcluirMinhaConta(ComSenha());

        await using var contexto = _banco.NovoContexto();
        var conta = await contexto.Usuarios.SingleAsync(u => u.Id == id);
        Assert.Equal("Usuário removido", conta.Nome);
        Assert.Null(conta.Email);
        Assert.Null(conta.Cpf);
        Assert.Null(conta.SenhaHash);
        Assert.NotNull(conta.ExcluidoEm);
        Assert.NotEqual(Stamp, conta.SecurityStamp);
        Assert.Empty(await contexto.UsuariosLocal.ToListAsync());
        Assert.Empty(await contexto.ConviteTokens.ToListAsync());
        Assert.NotNull((await contexto.RefreshTokens.SingleAsync()).RevogadoEm);
        var mantida = await contexto.Piscinas.SingleAsync();
        Assert.Equal((piscina.Id, id), (mantida.Id, mantida.UsuarioId));
    }

    [Fact]
    public async Task ExcluirMinhaConta_Sucesso_GravaUmaAuditoriaPropriaSemDadosPessoais()
    {
        var id = GravarConta();

        await CriarService(Autenticar(id)).ExcluirMinhaConta(ComSenha());

        var entry = Assert.Single(_auditorias);
        Assert.Equal(AuditActions.UsuarioDelete, entry.Action);
        Assert.True(entry.Success);
        Assert.Equal(id, entry.EntityId);
        Assert.Equal("Conta excluída pela própria pessoa e anonimizada", entry.Summary);
        VerificarSemDadosPessoais(entry);
    }

    // Conexão perdida após o commit

    // Simula a execution strategy: confirma a transação e roda o bloco de novo.
    private sealed class UnitOfWorkQueRepete(IUnitOfWork real) : IUnitOfWork
    {
        public async Task ExecuteAsync(Func<Task> operacao)
        {
            await real.ExecuteAsync(operacao);
            await real.ExecuteAsync(operacao);
        }

        public Task<T> ExecuteAsync<T>(Func<Task<T>> operacao) => throw new NotSupportedException();
    }

    [Fact]
    public async Task ExcluirMinhaConta_BlocoRepetidoAposCommit_ConcluiComUmaAuditoria()
    {
        var id = GravarConta();
        Vincular(id, _localAtivo);
        Vincular(GravarConta(email: "colega@example.com"), _localAtivo);
        var unitOfWork = new UnitOfWorkQueRepete(new UnitOfWork(_contexto));

        await CriarService(Autenticar(id), unitOfWork).ExcluirMinhaConta(ComSenha());

        Assert.True(await EstaExcluida(id));
        Assert.Equal(AuditActions.UsuarioDelete, Assert.Single(_auditorias).Action);
    }

    [Fact]
    public async Task ExcluirMinhaConta_KeyNotFoundSemContaExcluida_PropagaOErroSemAuditar()
    {
        var id = GravarConta();
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork
            .Setup(u => u.ExecuteAsync(It.IsAny<Func<Task>>()))
            .ThrowsAsync(new KeyNotFoundException("falha simulada"));

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => CriarService(Autenticar(id), unitOfWork.Object).ExcluirMinhaConta(ComSenha())
        );

        Assert.False(await EstaExcluida(id));
        Assert.Empty(_auditorias);
    }

    // Trava. Um trigger registra os Locais atualizados, já que o UPDATE não muda valor algum.

    [Fact]
    public async Task TravarLocaisAdministrados_VariosVinculos_AtualizaSoOsAdministradosUmaVezEmOrdem()
    {
        var id = GravarConta();
        var administrados = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToList();
        var inativo = Guid.NewGuid();
        foreach (var localId in administrados.Append(inativo))
            Gravar(new Local { Id = localId, Nome = $"Local {localId}" });
        foreach (var localId in administrados)
            Vincular(id, localId);
        Vincular(id, administrados[0]); // duplicado
        Vincular(id, inativo, ativo: false);
        Vincular(id, _localAtivo, Perfil.Operador);
        Vincular(id, localId: null);
        Vincular(GravarConta(email: "colega@example.com"), _outroLocal);
        await _contexto.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE Travas (Ordem INTEGER PRIMARY KEY AUTOINCREMENT, LocalId TEXT);
            CREATE TRIGGER RegistrarTrava AFTER UPDATE ON Locais
            BEGIN INSERT INTO Travas (LocalId) VALUES (NEW.Id); END;
            """
        );

        await new UsuarioLocalRepository(_contexto).TravarLocaisAdministrados(id);

        var travados = await _contexto
            .Database.SqlQueryRaw<string>("SELECT LocalId AS Value FROM Travas ORDER BY Ordem")
            .ToListAsync();
        Assert.Equal(administrados.Order(), travados.Select(Guid.Parse));
        Assert.Equal(
            LocalAtivo,
            (await _contexto.Locais.AsNoTracking().SingleAsync(l => l.Id == _localAtivo)).Nome
        );
    }

    // GET me

    private static JsonElement ComoJson(UsuarioResponseDto dto) =>
        JsonSerializer.SerializeToElement(dto, JsonSerializerOptions.Web);

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task GetMeuPerfil_ContaComOuSemSenha_InformaPossuiSenha(
        bool semSenha,
        bool esperado
    )
    {
        var id = GravarConta(semSenha: semSenha);

        var perfil = await CriarService(Autenticar(id)).GetMeuPerfil();

        Assert.Equal(esperado, ComoJson(perfil!).GetProperty("possuiSenha").GetBoolean());
    }

    [Fact]
    public async Task DemaisRespostasDeUsuario_ContaComSenha_NaoEnviamCamposExclusivosDoMe()
    {
        var id = GravarConta();
        Vincular(id, _localAtivo);
        var service = CriarService(Autenticar(id));

        UsuarioResponseDto[] respostas =
        [
            await service.GetById(id),
            Assert.Single(await service.Show()),
            await service.UpdateMyProfileAsync(new UsuarioRequestUpdateDto { Nome = "Novo nome" }),
            await service.Update(id, new UsuarioRequestUpdateDto { Nome = "Outro nome" }),
        ];

        Assert.All(
            respostas,
            r =>
            {
                Assert.False(ComoJson(r).TryGetProperty("possuiSenha", out _));
                Assert.False(ComoJson(r).TryGetProperty("contaDemonstracao", out _));
            }
        );
    }

    // Conta de demonstração: a senha é pública, então ela não pode mexer em si mesma.

    private const string EmailDemonstracao = "demo@example.com";

    private async Task VerificarNegadaSemAlterar(Func<Task> operacao)
    {
        var antes = await Retrato();

        await Assert.ThrowsAsync<PermissaoNegadaException>(operacao);

        Assert.Equal(antes, await Retrato());
        Assert.Empty(_auditorias);
    }

    // Gravado e configurado podem diferir em maiúsculas, nos dois sentidos.
    [Theory]
    [InlineData(EmailDemonstracao, EmailDemonstracao)]
    [InlineData("Demo@Example.com", EmailDemonstracao)]
    [InlineData(EmailDemonstracao, "DEMO@EXAMPLE.COM")]
    public async Task ExcluirMinhaConta_ContaDemonstracaoComSenhaCerta_NegaSemAlterarNemAuditar(
        string gravado,
        string configurado
    )
    {
        var id = GravarConta(email: gravado);
        var service = CriarService(Autenticar(id), emailDemonstracao: configurado);

        await VerificarNegadaSemAlterar(() => service.ExcluirMinhaConta(ComSenha()));
    }

    [Theory]
    [InlineData(EmailDemonstracao, "Novo nome", null)]
    [InlineData(EmailDemonstracao, null, "novo@example.com")]
    [InlineData("Demo@Example.com", "Novo nome", null)]
    [InlineData("Demo@Example.com", null, "novo@example.com")]
    public async Task UpdateMyProfileAsync_ContaDemonstracao_NegaSemAlterar(
        string gravado,
        string? nome,
        string? email
    )
    {
        var id = GravarConta(email: gravado);
        var service = CriarService(Autenticar(id), emailDemonstracao: EmailDemonstracao);

        await VerificarNegadaSemAlterar(
            () => service.UpdateMyProfileAsync(new() { Nome = nome, Email = email })
        );
    }

    [Fact]
    public async Task ExcluirMinhaConta_OutraContaComDemonstracaoConfigurada_ExcluiAConta()
    {
        var id = GravarConta();
        var demonstracao = GravarConta(email: EmailDemonstracao);

        await CriarService(Autenticar(id), emailDemonstracao: EmailDemonstracao)
            .ExcluirMinhaConta(ComSenha());

        Assert.True(await EstaExcluida(id));
        Assert.False(await EstaExcluida(demonstracao));
    }

    // Vale o e-mail gravado, não o do corpo. Aqui ninguém usa ainda o e-mail da
    // demonstração; se usasse, a recusa seria por e-mail repetido.
    [Theory]
    [InlineData(null, Email)]
    [InlineData(EmailDemonstracao, EmailDemonstracao)]
    public async Task UpdateMyProfileAsync_OutraConta_GravaMesmoComEmailDaDemonstracaoNoCorpo(
        string? emailNoCorpo,
        string emailEsperado
    )
    {
        var id = GravarConta();

        await CriarService(Autenticar(id), emailDemonstracao: EmailDemonstracao)
            .UpdateMyProfileAsync(new() { Nome = "Novo nome", Email = emailNoCorpo });

        await using var contexto = _banco.NovoContexto();
        var conta = await contexto.Usuarios.SingleAsync();
        Assert.Equal(("Novo nome", emailEsperado), (conta.Nome, conta.Email));
    }

    // Conta com e-mail nulo ou vazio não pode "coincidir" com a configuração que falta.
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData(null, EmailDemonstracao)]
    [InlineData("", EmailDemonstracao)]
    public async Task ContaDemonstracao_SemConfiguracao_NaoProtegeNinguem(
        string? configurado,
        string? gravado
    )
    {
        var id = GravarConta(email: gravado);
        var service = CriarService(Autenticar(id), emailDemonstracao: configurado);

        await service.UpdateMyProfileAsync(new() { Nome = "Novo nome" });
        var perfil = await service.GetMeuPerfil();
        await service.ExcluirMinhaConta(ComSenha());

        Assert.Equal("Novo nome", perfil!.Nome);
        Assert.False(perfil.ContaDemonstracao);
        Assert.True(await EstaExcluida(id));
    }

    [Fact]
    public async Task ContaDemonstracao_SuperAdmin_EditaEDesativa()
    {
        var id = GravarConta(email: EmailDemonstracao);
        var service = CriarService(
            Autenticar(Guid.NewGuid(), Role.SuperAdmin),
            emailDemonstracao: EmailDemonstracao
        );

        await service.Update(id, new() { Nome = "Novo nome" });
        await using (var contexto = _banco.NovoContexto())
            Assert.Equal("Novo nome", (await contexto.Usuarios.SingleAsync()).Nome);

        await service.Delete(id);
        Assert.True(await EstaExcluida(id));
    }

    [Theory]
    [InlineData("Demo@Example.com", true)]
    [InlineData(Email, false)]
    public async Task GetMeuPerfil_PorEmailGravado_InformaContaDemonstracao(
        string gravado,
        bool esperado
    )
    {
        var id = GravarConta(email: gravado);

        var perfil = await CriarService(Autenticar(id), emailDemonstracao: EmailDemonstracao)
            .GetMeuPerfil();

        Assert.Equal(esperado, ComoJson(perfil!).GetProperty("contaDemonstracao").GetBoolean());
    }
}
