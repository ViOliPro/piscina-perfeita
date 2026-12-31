using Microsoft.EntityFrameworkCore;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Models;

namespace PiscinaPerfeita.Api.Repository.Usuarios;

public class UsuarioRepository : IUsuarioRepository
{
    private const string NomeUsuarioRemovido = "Usuário removido";

    private readonly Data.PiscinaPerfeitaContext _context;

    public UsuarioRepository(Data.PiscinaPerfeitaContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    // Conta desativada não é encontrada por nenhuma busca nem alterada por
    // nenhuma escrita deste repositório; é isso que impede login, renovação de
    // sessão, troca de Local e redefinição de senha. O filtro fica aqui, e não
    // no contexto, para o histórico continuar visível (ver Usuario.ExcluidoEm).
    private Task<Usuario?> BuscarAtivo(Guid id) =>
        _context.Usuarios.FirstOrDefaultAsync(u => u.Id == id && u.ExcluidoEm == null);

    public Task<bool> EstaExcluido(Guid id) =>
        _context.Usuarios.AnyAsync(u => u.Id == id && u.ExcluidoEm != null);

    public async Task<List<UsuarioResponseDto>> Show()
    {
        return await _context
            .Usuarios.Where(u => u.ExcluidoEm == null)
            .Select(u => new UsuarioResponseDto
            {
                Id = u.Id,
                Nome = u.Nome,
                Email = u.Email ?? string.Empty,
                Cpf = u.Cpf ?? string.Empty,
                CreatedAt = u.CreatedAt,
                Role = u.Role,
                Piscinas = u
                    .Piscinas.Where(p => p.UsuarioId == u.Id)
                    .Select(p => new NomeIdDto(p.Id, p.Nome))
                    .ToList(),
            })
            .ToListAsync();
    }

    public async Task<List<UsuarioResponseDto>> FilterRoleUsuario(Guid localId)
    {
        var usuarioDto = await _context
            .Usuarios.Where(u =>
                u.Role == Role.Usuario
                && u.ExcluidoEm == null
                && u.UsuariosLocais.Any(ul => ul.LocalId == localId && ul.Ativo)
            )
            .Select(u => new UsuarioResponseDto
            {
                Id = u.Id,
                Nome = u.Nome,
                Email = u.Email ?? string.Empty,
                Cpf = u.Cpf ?? string.Empty,
                CreatedAt = u.CreatedAt,
                Role = u.Role,

                Perfil = u
                    .UsuariosLocais.Where(ul => ul.LocalId == localId && ul.Ativo)
                    .Select(ul => ul.Perfil)
                    .FirstOrDefault(),
                Piscinas = u
                    .Piscinas.Where(p => p.UsuarioId == u.Id)
                    .Select(p => new NomeIdDto(p.Id, p.Nome))
                    .ToList(),
            })
            .ToListAsync();

        return usuarioDto;
    }

    public async Task<UsuarioResponseDto?> GetByIdDto(Guid id)
    {
        var usuarioDto = await _context
            .Usuarios.Where(u => u.Id == id && u.ExcluidoEm == null)
            .Select(u => new UsuarioResponseDto
            {
                Id = u.Id,
                Nome = u.Nome,
                Email = u.Email ?? string.Empty,
                Cpf = u.Cpf ?? string.Empty,
                CreatedAt = u.CreatedAt,
                Role = u.Role,
                Piscinas = u
                    .Piscinas.Where(p => p.UsuarioId == id)
                    .Select(p => new NomeIdDto(p.Id, p.Nome))
                    .ToList(),
            })
            .FirstOrDefaultAsync();

        return usuarioDto ?? null;
    }

    public async Task Create(Usuario usuario)
    {
        _context.Usuarios.Add(usuario);
        await _context.SaveChangesAsync();
    }

    public async Task Update(Guid id, Usuario usuario)
    {
        var user = await BuscarAtivo(id);
        if (user == null)
            throw new KeyNotFoundException($"Usuário com ID {id} não encontrado.");

        user.Nome = usuario.Nome;
        user.Email = usuario.Email;
        user.SenhaHash = usuario.SenhaHash;
        user.Role = usuario.Role;
        // CORRIGIDO: SecurityStamp nunca era persistido aqui, então trocar de
        // e-mail (UpdateMyProfileAsync) ou redefinir senha (UpdatePasswordResetToken)
        // rotacionava o valor em memória mas o JWT antigo continuava válido
        // pra sempre — o middleware que compara security_stamp nunca via a
        // mudança. Callers que não querem rotacionar devem passar o stamp atual.
        user.SecurityStamp = usuario.SecurityStamp;

        await _context.SaveChangesAsync();
    }

    // Dedicado ao SwitchLocal: atualiza só o UltimoLocalId. Antes o SwitchLocal
    // reaproveitava o Update() genérico acima (pensado pra edição de perfil),
    // que (a) não toca em UltimoLocalId — então a escolha nunca era persistida
    // de verdade — e (b) zera o SenhaHash toda vez, porque o objeto Usuario
    // passado pra ele era montado do zero sem preencher esse campo.
    public async Task UpdateUltimoLocal(Guid id, Guid localId)
    {
        var user = await BuscarAtivo(id);
        if (user == null)
            throw new KeyNotFoundException($"Usuário com ID {id} não encontrado.");

        user.UltimoLocalId = localId;

        await _context.SaveChangesAsync();
    }

    public async Task AceitarTermos(Guid id, string versao)
    {
        var user = await BuscarAtivo(id);
        if (user == null)
            throw new KeyNotFoundException($"Usuário com ID {id} não encontrado.");

        user.TermosAceitosVersao = versao;
        user.TermosAceitosEm = DateTimeOffset.UtcNow;

        await _context.SaveChangesAsync();
    }

    // ExecuteUpdate em vez de carregar e salvar: a execution strategy pode repetir
    // a transação, e uma entidade já marcada como salva no ChangeTracker não seria
    // gravada de novo — a conta pareceria desativada sem ter sido.
    public async Task Anonimizar(Guid id)
    {
        var agora = DateTimeOffset.UtcNow;
        var novoStamp = Guid.NewGuid().ToString();

        var alterados = await _context
            .Usuarios.Where(u => u.Id == id && u.ExcluidoEm == null)
            .ExecuteUpdateAsync(s =>
                s.SetProperty(u => u.Nome, NomeUsuarioRemovido)
                    .SetProperty(u => u.Email, (string?)null)
                    .SetProperty(u => u.Cpf, (string?)null)
                    .SetProperty(u => u.SenhaHash, (string?)null)
                    .SetProperty(u => u.LoginGoogle, false)
                    .SetProperty(u => u.SecurityStamp, novoStamp)
                    .SetProperty(u => u.ExcluidoEm, agora)
            );

        if (alterados == 0)
            throw new KeyNotFoundException($"Usuário com ID {id} não encontrado.");
    }

    public async Task InvalidarPasswordResetTokens(Guid usuarioId)
    {
        var agora = DateTime.UtcNow;

        await _context
            .PasswordResetTokens.Where(t => t.UsuarioId == usuarioId && t.UsadoEm == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UsadoEm, agora));
    }

    // Um convite pendente deixaria a pessoa recriar o acesso logo após a
    // desativação. Os já usados também saem: nada depende deles, e guardariam o
    // e-mail que a anonimização apaga do cadastro.
    public async Task ApagarConvitesRecebidos(Guid usuarioId)
    {
        await _context
            .ConviteTokens.Where(c =>
                _context.Usuarios.Any(u =>
                    u.Id == usuarioId
                    && u.Email != null
                    && u.Email.ToLower() == c.Email.ToLower()
                )
            )
            .ExecuteDeleteAsync();
    }

    public async Task InvalidarConvitesEmitidos(Guid usuarioId)
    {
        var agora = DateTime.UtcNow;

        await _context
            .ConviteTokens.Where(c => c.CriadoPorId == usuarioId && c.UsadoEm == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsadoEm, agora));
    }

    public async Task<Usuario?> GetByEmail(string email)
    {
        var user = await _context
            .Usuarios.IgnoreQueryFilters()
            .Where(u => u.Email == email && u.ExcluidoEm == null)
            .FirstOrDefaultAsync();

        return user;
    }

    public async Task<Usuario?> GetNameById(Guid id)
    {
        return await BuscarAtivo(id);
    }

    public async Task<Usuario?> GetPasswordById(Guid id)
    {
        return await BuscarAtivo(id);
    }

    public async Task<Usuario?> GetById(Guid id)
    {
        var usuarioDto = await _context
            .Usuarios.Where(u => u.Id == id && u.ExcluidoEm == null)
            .Select(u => new Usuario
            {
                Id = u.Id,
                Nome = u.Nome,
                Email = u.Email ?? string.Empty,
                Cpf = u.Cpf ?? string.Empty,
                CreatedAt = u.CreatedAt,
                Role = u.Role,
                SecurityStamp = u.SecurityStamp,
                LocalId = u.LocalId,
                UltimoLocalId = u.UltimoLocalId,
                TermosAceitosVersao = u.TermosAceitosVersao,
                TermosAceitosEm = u.TermosAceitosEm,
            })
            .FirstOrDefaultAsync();

        return usuarioDto ?? null;
    }

    public async Task PasswordResetToken(PasswordResetToken token)
    {
        _context.PasswordResetTokens.Add(token);
        await _context.SaveChangesAsync();
    }

    public async Task<PasswordResetToken?> GetPasswordResetToken(string tokenHash)
    {
        var token = await _context
            .PasswordResetTokens.IgnoreQueryFilters()
            .Include(t => t.Usuario)
            .FirstOrDefaultAsync(t =>
                t.TokenHash == tokenHash && t.Usuario.ExcluidoEm == null
            );

        return token;
    }

    public async Task UpdatePasswordResetToken(PasswordResetToken token)
    {
        _context.PasswordResetTokens.Update(token);
        await _context.SaveChangesAsync();
    }

    public async Task CriarConvite(ConviteToken convite)
    {
        _context.ConviteTokens.Add(convite);
        await _context.SaveChangesAsync();
    }

    public async Task<ConviteToken?> GetConviteByHash(string tokenHash)
    {
        return await _context
            .ConviteTokens.IgnoreQueryFilters()
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash);
    }

    public async Task UpdateConvite(ConviteToken convite)
    {
        _context.ConviteTokens.Update(convite);
        await _context.SaveChangesAsync();
    }

    // Rotaciona o SecurityStamp isoladamente — usado sempre que uma mudança
    // de permissão (Perfil/Role) precisa invalidar tokens já emitidos, sem
    // depender de o caller montar um objeto Usuario completo (evita o mesmo
    // bug que o UpdateUltimoLocal corrigiu: zerar campos por reconstrução
    // incompleta do objeto).
    public async Task RotateSecurityStamp(Guid id)
    {
        var user = await BuscarAtivo(id);
        if (user == null)
            throw new KeyNotFoundException($"Usuário com ID {id} não encontrado.");

        user.SecurityStamp = Guid.NewGuid().ToString();

        await _context.SaveChangesAsync();
    }

    // Busca o convite mais recente e ainda válido (não usado, não expirado)
    // para um e-mail. A validação de "ainda vale" fica aqui na query mesmo
    // (diferente de GetConviteByHash, que devolve cru pro Service decidir)
    // porque aqui o caller só precisa saber "existe convite utilizável?" —
    // não há fluxo que precise inspecionar um convite expirado por e-mail.
    // IgnoreQueryFilters pelo mesmo motivo de GetByEmail: chamado durante
    // login, antes de qualquer contexto de tenant/JWT existir.
    public async Task<ConviteToken?> GetConviteAtivoByEmail(string email)
    {
        return await _context
            .ConviteTokens.IgnoreQueryFilters()
            .Where(c => c.Email == email && c.UsadoEm == null && c.ExpiraEm > DateTime.UtcNow)
            .OrderByDescending(c => c.ExpiraEm)
            .FirstOrDefaultAsync();
    }

    public async Task MarcarLoginGoogle(Guid id)
    {
        var user = await BuscarAtivo(id);
        if (user == null)
            throw new KeyNotFoundException($"Usuário com ID {id} não encontrado.");

        user.LoginGoogle = true;
        await _context.SaveChangesAsync();
    }
}
