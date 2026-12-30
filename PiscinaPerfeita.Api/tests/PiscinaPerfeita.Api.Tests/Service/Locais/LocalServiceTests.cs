using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Locais;
using PiscinaPerfeita.Api.Repository.UsuariosLocal;
using PiscinaPerfeita.Api.Service.Locais;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Locais;

// Regra da etapa 0: alterar e excluir Local é exclusivo do SuperAdmin.
// Um Administrador de um Local (Role comum + Perfil Administrador) não pode.
public class LocalServiceTests
{
    private readonly Mock<ILocalRepository> _localRepository = new();
    private readonly Mock<IUsuarioLocalRepository> _usuarioLocalRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly LocalService _service;

    public LocalServiceTests()
    {
        _unitOfWork
            .Setup(u => u.ExecuteAsync(It.IsAny<Func<Task>>()))
            .Returns((Func<Task> operacao) => operacao());

        _service = new LocalService(
            _localRepository.Object,
            _usuarioLocalRepository.Object,
            _user.Object,
            _unitOfWork.Object
        );
    }

    private static CurrentUser UsuarioAdministradorDeLocal(Guid userId) =>
        new()
        {
            UserId = userId,
            LocalId = Guid.NewGuid(),
            Role = Role.Usuario,
            Perfil = Perfil.Administrador,
        };

    private static CurrentUser UsuarioSuperAdmin(Guid userId) =>
        new()
        {
            UserId = userId,
            Role = Role.SuperAdmin,
            Perfil = Perfil.Administrador,
        };

    private static LocalRequestDto DadosLocal() =>
        new()
        {
            Nome = "Condomínio Teste",
            Cidade = "Belo Horizonte",
            Estado = "MG",
            Pais = "Brasil",
        };

    [Fact]
    public async Task Update_UsuarioAdministradorDeLocal_LancaUnauthorizedAccessException()
    {
        var userId = Guid.NewGuid();
        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(UsuarioAdministradorDeLocal(userId));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _service.Update(Guid.NewGuid(), DadosLocal())
        );

        _localRepository.Verify(r => r.Update(It.IsAny<Guid>(), It.IsAny<Local>()), Times.Never);
    }

    [Fact]
    public async Task Delete_UsuarioAdministradorDeLocal_LancaUnauthorizedAccessException()
    {
        var userId = Guid.NewGuid();
        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(UsuarioAdministradorDeLocal(userId));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _service.Delete(Guid.NewGuid())
        );

        _localRepository.Verify(r => r.Delete(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Update_UsuarioSuperAdmin_PassaNaChecagemEAtualizaLocal()
    {
        var userId = Guid.NewGuid();
        var localId = Guid.NewGuid();
        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(UsuarioSuperAdmin(userId));
        _localRepository
            .Setup(r => r.GetById(localId))
            .ReturnsAsync(new LocalResponseDto { Id = localId, Nome = "Antigo" });

        var resultado = await _service.Update(localId, DadosLocal());

        Assert.Equal(localId, resultado.Id);
        _localRepository.Verify(r => r.Update(localId, It.IsAny<Local>()), Times.Once);
    }

    [Fact]
    public async Task Delete_UsuarioSuperAdmin_PassaNaChecagemERemoveLocal()
    {
        var userId = Guid.NewGuid();
        var localId = Guid.NewGuid();
        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(UsuarioSuperAdmin(userId));
        _localRepository
            .Setup(r => r.GetById(localId))
            .ReturnsAsync(new LocalResponseDto { Id = localId, Nome = "Existente" });

        await _service.Delete(localId);

        _localRepository.Verify(r => r.Delete(localId), Times.Once);
    }

    // Regressão: criar Local continua permitido para Administrador.
    [Fact]
    public async Task Create_UsuarioAdministrador_CriaLocalEVinculaCriador()
    {
        var userId = Guid.NewGuid();
        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(UsuarioAdministradorDeLocal(userId));
        _usuarioLocalRepository
            .Setup(r => r.GetAllByUserId(userId))
            .ReturnsAsync(
                new List<UsuarioLocalResponseDto>
                {
                    new() { UsuarioId = userId, LocalId = Guid.NewGuid(), Perfil = Perfil.Administrador },
                }
            );

        var resultado = await _service.Create(DadosLocal());

        Assert.Equal("Condomínio Teste", resultado.Nome);
        _localRepository.Verify(r => r.Create(It.IsAny<Local>()), Times.Once);
        _usuarioLocalRepository.Verify(
            r =>
                r.Create(
                    It.Is<UsuarioLocal>(v =>
                        v.UsuarioId == userId
                        && v.Perfil == Perfil.Administrador
                        && v.EhAdministradorPai
                    )
                ),
            Times.Once
        );
    }
}
