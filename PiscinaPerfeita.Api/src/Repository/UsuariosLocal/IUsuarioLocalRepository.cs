using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Models;

namespace PiscinaPerfeita.Api.Repository.UsuariosLocal
{
    public interface IUsuarioLocalRepository
    {
        Task<List<UsuarioLocalResponseDto>> Show();

        Task<UsuarioLocalResponseDto?> GetById(Guid id);

        Task<UsuarioLocalResponseDto?> GetByUserId(Guid userId);

        // Retorna TODOS os vínculos ativos do usuário (para o seletor de "Trocar Local")
        Task<List<UsuarioLocalResponseDto>> GetAllByUserId(Guid userId);

        Task<int> QtdUserByLocal(Guid id);

        Task Create(UsuarioLocal usuarioLocal);

        Task Update(Guid id, UsuarioLocal usuarioLocal);

        Task Delete(Guid id);

        // Podem existir vínculos duplicados do mesmo usuário no mesmo Local; as
        // operações abaixo consideram todos, inclusive os inativos.
        Task DeleteByUsuarioELocal(Guid usuarioId, Guid localId);

        Task DeleteAllByUsuario(Guid usuarioId);

        Task<bool> EhAdministradorPaiNoLocal(Guid usuarioId, Guid localId);

        // Trava, até o fim da transação atual, os Locais em que o usuário é
        // Administrador ativo. Fora de uma transação não tem efeito.
        Task TravarLocaisAdministrados(Guid usuarioId);

        // Nomes dos Locais em que o usuário é o único Administrador ativo.
        Task<List<string>> LocaisSemOutroAdministrador(Guid usuarioId);

        Task<UsuarioLocal?> Vinculo(Guid userId, Guid newLocalId);
    }
}
