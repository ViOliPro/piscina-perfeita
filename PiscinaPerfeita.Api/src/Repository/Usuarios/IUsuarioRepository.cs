using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Models;

namespace PiscinaPerfeita.Api.Repository.Usuarios
{
    // Todas as buscas ignoram contas desativadas (Usuario.ExcluidoEm).
    public interface IUsuarioRepository
    {
        Task<List<UsuarioResponseDto>> Show();

        Task<UsuarioResponseDto?> GetByIdDto(Guid id);

        //Se o usuario logado for um usuario
        //A lista de usuario lista apenas Usuarios daquele Local
        // Não lista nenhum usuario com a Role SuperAdmin
        Task<List<UsuarioResponseDto>> FilterRoleUsuario(Guid localId);

        Task Create(Usuario usuario);

        Task Update(Guid id, Usuario usuario);

        Task UpdateUltimoLocal(Guid id, Guid localId);
        Task AceitarTermos(Guid id, string versao);

        // Desativa a conta e apaga nome, e-mail, CPF e senha. Irreversível.
        // Não existe exclusão física: o histórico aponta para o usuário.
        Task Anonimizar(Guid id);

        Task InvalidarPasswordResetTokens(Guid usuarioId);

        // Precisa rodar antes de Anonimizar: usa o e-mail que ainda está na conta.
        Task ApagarConvitesRecebidos(Guid usuarioId);

        Task InvalidarConvitesEmitidos(Guid usuarioId);

        Task<bool> EstaExcluido(Guid id);

        Task<Usuario?> GetByEmail(string email);

        Task<Usuario?> GetNameById(Guid id);

        Task<Usuario?> GetPasswordById(Guid id);
        Task<Usuario?> GetById(Guid id);
        Task PasswordResetToken(PasswordResetToken token);
        Task UpdatePasswordResetToken(PasswordResetToken token);

        Task<PasswordResetToken?> GetPasswordResetToken(string tokenHash);

        Task CriarConvite(ConviteToken convite);
        Task UpdateConvite(ConviteToken convite);
        Task<ConviteToken?> GetConviteByHash(string tokenHash);
        Task RotateSecurityStamp(Guid id);

        Task<ConviteToken?> GetConviteAtivoByEmail(string email);

        // IUsuarioRepository.cs
        Task MarcarLoginGoogle(Guid id);
    }
}
