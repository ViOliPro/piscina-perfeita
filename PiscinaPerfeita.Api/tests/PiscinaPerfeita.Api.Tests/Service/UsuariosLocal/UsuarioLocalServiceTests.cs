using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Locais;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Repository.UsuariosLocal;
using PiscinaPerfeita.Api.Service.UsuariosLocal;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.UsuariosLocal;

// Regra da etapa 0: um Administrador comum só vincula diretamente um usuário que já
// faz parte de outro Local que ele administra. Usuário sem vínculo entra só por convite.
// SuperAdmin não passa por essa regra.
public class UsuarioLocalServiceTests
{
    private readonly Mock<IUsuarioLocalRepository> _usuarioLocalRepository = new();
    private readonly Mock<ILocalRepository> _localRepository = new();
    private readonly Mock<IUsuarioRepository> _usuarioRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly UsuarioLocalService _service;

    public UsuarioLocalServiceTests()
    {
        _unitOfWork
            .Setup(u => u.ExecuteAsync(It.IsAny<Func<Task>>()))
            .Returns((Func<Task> operacao) => operacao());

        _service = new UsuarioLocalService(
            _usuarioLocalRepository.Object,
            _localRepository.Object,
            _usuarioRepository.Object,
            _user.Object,
            _unitOfWork.Object
        );
    }

    private static CurrentUser Administrador(Guid userId, Guid localId) =>
        new()
        {
            UserId = userId,
            LocalId = localId,
            Role = Role.Usuario,
            Perfil = Perfil.Administrador,
        };

    private static CurrentUser SuperAdmin(Guid userId) =>
        new()
        {
            UserId = userId,
            Role = Role.SuperAdmin,
            Perfil = Perfil.Administrador,
        };

    private static UsuarioLocalResponseDto Vinculo(
        Guid usuarioId,
        Guid? localId,
        Perfil perfil = Perfil.Visualizador,
        bool administradorPai = false
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UsuarioId = usuarioId,
            LocalId = localId,
            Perfil = perfil,
            EhAdministradorPai = administradorPai,
        };

    private void DefinirVinculos(Guid usuarioId, params UsuarioLocalResponseDto[] vinculos) =>
        _usuarioLocalRepository
            .Setup(r => r.GetAllByUserId(usuarioId))
            .ReturnsAsync(vinculos.ToList());

    private void DefinirLocalExistente(Guid localId) =>
        _localRepository
            .Setup(r => r.GetById(localId))
            .ReturnsAsync(new LocalResponseDto { Id = localId, Nome = "Local teste" });

    // Create

    [Fact]
    public async Task Create_AdminVinculaUsuarioQueJaEstaEmOutroLocalAdministrado_CriaVinculoNoLocalAtivo()
    {
        var adminId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();
        var localAtivo = Guid.NewGuid();
        var outroLocalAdministrado = Guid.NewGuid();

        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(Administrador(adminId, localAtivo));
        _user.Setup(u => u.GetUserId()).Returns(adminId);
        DefinirVinculos(
            adminId,
            Vinculo(adminId, localAtivo, Perfil.Administrador),
            Vinculo(adminId, outroLocalAdministrado, Perfil.Administrador)
        );
        DefinirVinculos(usuarioId, Vinculo(usuarioId, outroLocalAdministrado));
        DefinirLocalExistente(localAtivo);

        // O LocalId do dto é ignorado para o Administrador: o vínculo nasce no Local ativo.
        var dto = new UsuarioLocalRequestDto
        {
            UsuarioId = usuarioId,
            LocalId = outroLocalAdministrado,
            Perfil = Perfil.Operador,
        };

        var resultado = await _service.Create(dto);

        Assert.Equal(localAtivo, resultado.LocalId);
        Assert.Equal(usuarioId, resultado.UsuarioId);
        _usuarioLocalRepository.Verify(
            r =>
                r.Create(
                    It.Is<UsuarioLocal>(v =>
                        v.UsuarioId == usuarioId
                        && v.LocalId == localAtivo
                        && !v.EhAdministradorPai
                    )
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Create_AdminVinculaUsuarioSemNenhumVinculo_LancaPermissaoNegadaException()
    {
        var adminId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();
        var localAtivo = Guid.NewGuid();

        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(Administrador(adminId, localAtivo));
        _user.Setup(u => u.GetUserId()).Returns(adminId);
        DefinirVinculos(adminId, Vinculo(adminId, localAtivo, Perfil.Administrador));
        DefinirVinculos(usuarioId);
        DefinirLocalExistente(localAtivo);

        var dto = new UsuarioLocalRequestDto { UsuarioId = usuarioId, Perfil = Perfil.Operador };

        var excecao = await Assert.ThrowsAsync<PermissaoNegadaException>(
            () => _service.Create(dto)
        );

        Assert.IsAssignableFrom<UnauthorizedAccessException>(excecao);
        _usuarioLocalRepository.Verify(r => r.Create(It.IsAny<UsuarioLocal>()), Times.Never);
    }

    // O usuário alvo está em um Local onde o administrador só é Operador: não conta como
    // "Local que ele administra", então a vinculação é negada.
    [Fact]
    public async Task Create_AdminVinculaUsuarioSoEmLocalQueNaoAdministra_LancaPermissaoNegadaException()
    {
        var adminId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();
        var localAtivo = Guid.NewGuid();
        var localOndeAdminEhOperador = Guid.NewGuid();

        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(Administrador(adminId, localAtivo));
        _user.Setup(u => u.GetUserId()).Returns(adminId);
        DefinirVinculos(
            adminId,
            Vinculo(adminId, localAtivo, Perfil.Administrador),
            Vinculo(adminId, localOndeAdminEhOperador, Perfil.Operador)
        );
        DefinirVinculos(usuarioId, Vinculo(usuarioId, localOndeAdminEhOperador));
        DefinirLocalExistente(localAtivo);

        var dto = new UsuarioLocalRequestDto { UsuarioId = usuarioId, Perfil = Perfil.Operador };

        await Assert.ThrowsAsync<PermissaoNegadaException>(() => _service.Create(dto));

        _usuarioLocalRepository.Verify(r => r.Create(It.IsAny<UsuarioLocal>()), Times.Never);
    }

    [Fact]
    public async Task Create_SuperAdminVinculaQualquerUsuario_CriaVinculoNoLocalInformado()
    {
        var superAdminId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();
        var localId = Guid.NewGuid();

        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(SuperAdmin(superAdminId));
        _user.Setup(u => u.GetUserId()).Returns(superAdminId);
        DefinirVinculos(usuarioId);
        DefinirLocalExistente(localId);

        var dto = new UsuarioLocalRequestDto
        {
            UsuarioId = usuarioId,
            LocalId = localId,
            Perfil = Perfil.Operador,
        };

        var resultado = await _service.Create(dto);

        Assert.Equal(localId, resultado.LocalId);
        _usuarioLocalRepository.Verify(
            r => r.Create(It.Is<UsuarioLocal>(v => v.UsuarioId == usuarioId && v.LocalId == localId)),
            Times.Once
        );
    }

    // Update

    [Fact]
    public async Task Update_AdminTrocaUsuarioParaQueNaoEstaEmLocalAdministrado_LancaPermissaoNegadaException()
    {
        var adminId = Guid.NewGuid();
        var localAtivo = Guid.NewGuid();
        var usuarioOriginal = Guid.NewGuid();
        var novoUsuarioSemVinculo = Guid.NewGuid();
        var vinculoId = Guid.NewGuid();

        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(Administrador(adminId, localAtivo));
        _user.Setup(u => u.GetUserId()).Returns(adminId);
        DefinirVinculos(adminId, Vinculo(adminId, localAtivo, Perfil.Administrador));
        DefinirVinculos(novoUsuarioSemVinculo);
        DefinirLocalExistente(localAtivo);
        _usuarioLocalRepository
            .Setup(r => r.GetById(vinculoId))
            .ReturnsAsync(
                new UsuarioLocalResponseDto
                {
                    Id = vinculoId,
                    UsuarioId = usuarioOriginal,
                    LocalId = localAtivo,
                    Perfil = Perfil.Visualizador,
                }
            );

        var dto = new UsuarioLocalRequestDto
        {
            UsuarioId = novoUsuarioSemVinculo,
            LocalId = localAtivo,
            Perfil = Perfil.Visualizador,
        };

        await Assert.ThrowsAsync<PermissaoNegadaException>(() => _service.Update(vinculoId, dto));

        _usuarioLocalRepository.Verify(
            r => r.Update(It.IsAny<Guid>(), It.IsAny<UsuarioLocal>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Update_AdminTrocaUsuarioParaQueEstaEmLocalAdministrado_AtualizaVinculo()
    {
        var adminId = Guid.NewGuid();
        var localAtivo = Guid.NewGuid();
        var outroLocalAdministrado = Guid.NewGuid();
        var usuarioOriginal = Guid.NewGuid();
        var novoUsuario = Guid.NewGuid();
        var vinculoId = Guid.NewGuid();

        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(Administrador(adminId, localAtivo));
        _user.Setup(u => u.GetUserId()).Returns(adminId);
        DefinirVinculos(
            adminId,
            Vinculo(adminId, localAtivo, Perfil.Administrador),
            Vinculo(adminId, outroLocalAdministrado, Perfil.Administrador)
        );
        DefinirVinculos(novoUsuario, Vinculo(novoUsuario, outroLocalAdministrado));
        DefinirLocalExistente(localAtivo);
        _usuarioLocalRepository
            .Setup(r => r.GetById(vinculoId))
            .ReturnsAsync(
                new UsuarioLocalResponseDto
                {
                    Id = vinculoId,
                    UsuarioId = usuarioOriginal,
                    LocalId = localAtivo,
                    Perfil = Perfil.Visualizador,
                }
            );

        var dto = new UsuarioLocalRequestDto
        {
            UsuarioId = novoUsuario,
            LocalId = localAtivo,
            Perfil = Perfil.Visualizador,
        };

        var resultado = await _service.Update(vinculoId, dto);

        Assert.Equal(novoUsuario, resultado.UsuarioId);
        _usuarioLocalRepository.Verify(
            r =>
                r.Update(
                    vinculoId,
                    It.Is<UsuarioLocal>(v => v.UsuarioId == novoUsuario && v.LocalId == localAtivo)
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Create_UsuarioJaVinculadoAoLocal_LancaInvalidOperationExceptionSemGravar()
    {
        var adminId = Guid.NewGuid();
        var usuarioId = Guid.NewGuid();
        var localAtivo = Guid.NewGuid();

        LogarAdministrador(adminId, localAtivo);
        DefinirVinculos(usuarioId, Vinculo(usuarioId, localAtivo));
        DefinirLocalExistente(localAtivo);

        var dto = new UsuarioLocalRequestDto { UsuarioId = usuarioId, Perfil = Perfil.Operador };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.Create(dto));

        _usuarioLocalRepository.Verify(r => r.Create(It.IsAny<UsuarioLocal>()), Times.Never);
    }

    // security_stamp: o perfil vem do JWT, então quem perde ou muda de acesso precisa
    // ter o token invalidado na hora.

    private void LogarAdministrador(Guid adminId, Guid localAtivo)
    {
        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(Administrador(adminId, localAtivo));
        _user.Setup(u => u.GetUserId()).Returns(adminId);
        DefinirVinculos(adminId, Vinculo(adminId, localAtivo, Perfil.Administrador));
    }

    private void LogarSuperAdmin()
    {
        var superAdminId = Guid.NewGuid();
        _user.Setup(u => u.GetCurrentUser()).ReturnsAsync(SuperAdmin(superAdminId));
        _user.Setup(u => u.GetUserId()).Returns(superAdminId);
    }

    private UsuarioLocalResponseDto DefinirVinculoExistente(
        Guid localId,
        Perfil perfil = Perfil.Operador,
        bool administradorPai = false
    )
    {
        var vinculo = Vinculo(Guid.NewGuid(), localId, perfil, administradorPai);
        _usuarioLocalRepository.Setup(r => r.GetById(vinculo.Id)).ReturnsAsync(vinculo);
        DefinirLocalExistente(localId);
        return vinculo;
    }

    private void VerificarNenhumaEscrita()
    {
        _usuarioLocalRepository.Verify(
            r => r.Update(It.IsAny<Guid>(), It.IsAny<UsuarioLocal>()),
            Times.Never
        );
        _usuarioLocalRepository.Verify(r => r.Delete(It.IsAny<Guid>()), Times.Never);
        _usuarioRepository.Verify(r => r.RotateSecurityStamp(It.IsAny<Guid>()), Times.Never);
    }

    [Theory]
    [InlineData(Perfil.Operador)]
    [InlineData(Perfil.Visualizador)] // troca de usuário e de perfil juntas
    public async Task Update_TrocaUsuarioDoVinculo_RotacionaSecurityStampDosDoisUsuarios(
        Perfil novoPerfil
    )
    {
        var localId = Guid.NewGuid();
        var novoUsuario = Guid.NewGuid();
        LogarSuperAdmin();
        DefinirVinculos(novoUsuario);
        var vinculo = DefinirVinculoExistente(localId, Perfil.Operador);

        await _service.Update(
            vinculo.Id,
            new UsuarioLocalRequestDto
            {
                UsuarioId = novoUsuario,
                LocalId = localId,
                Perfil = novoPerfil,
            }
        );

        _usuarioRepository.Verify(r => r.RotateSecurityStamp(vinculo.UsuarioId), Times.Once);
        _usuarioRepository.Verify(r => r.RotateSecurityStamp(novoUsuario), Times.AtLeastOnce);
    }

    [Fact]
    public async Task Update_MudaPerfil_RotacionaSecurityStampDoUsuario()
    {
        var localAtivo = Guid.NewGuid();
        LogarAdministrador(Guid.NewGuid(), localAtivo);
        var vinculo = DefinirVinculoExistente(localAtivo, Perfil.Operador);

        await _service.Update(
            vinculo.Id,
            new UsuarioLocalRequestDto
            {
                UsuarioId = vinculo.UsuarioId,
                LocalId = localAtivo,
                Perfil = Perfil.Visualizador,
            }
        );

        _usuarioRepository.Verify(r => r.RotateSecurityStamp(vinculo.UsuarioId), Times.Once);
        _usuarioRepository.Verify(r => r.RotateSecurityStamp(It.IsAny<Guid>()), Times.Once);
    }

    [Fact]
    public async Task Update_SemMudarUsuarioNemPerfil_NaoRotacionaSecurityStamp()
    {
        var localAtivo = Guid.NewGuid();
        LogarAdministrador(Guid.NewGuid(), localAtivo);
        var vinculo = DefinirVinculoExistente(localAtivo, Perfil.Operador);

        await _service.Update(
            vinculo.Id,
            new UsuarioLocalRequestDto
            {
                UsuarioId = vinculo.UsuarioId,
                LocalId = localAtivo,
                Perfil = Perfil.Operador,
            }
        );

        _usuarioLocalRepository.Verify(
            r => r.Update(vinculo.Id, It.IsAny<UsuarioLocal>()),
            Times.Once
        );
        _usuarioRepository.Verify(r => r.RotateSecurityStamp(It.IsAny<Guid>()), Times.Never);
    }

    [Fact]
    public async Task Delete_VinculoDoLocalAtivo_ExcluiERotacionaSecurityStampDoRemovido()
    {
        var localAtivo = Guid.NewGuid();
        LogarAdministrador(Guid.NewGuid(), localAtivo);
        var vinculo = DefinirVinculoExistente(localAtivo);

        await _service.Delete(vinculo.Id);

        _usuarioLocalRepository.Verify(r => r.Delete(vinculo.Id), Times.Once);
        _usuarioRepository.Verify(r => r.RotateSecurityStamp(vinculo.UsuarioId), Times.Once);
        _usuarioRepository.Verify(r => r.RotateSecurityStamp(It.IsAny<Guid>()), Times.Once);
    }

    // Administrador Pai e isolamento entre Locais

    [Fact]
    public async Task Update_AdminAlteraVinculoDoAdministradorPai_LancaPermissaoNegadaExceptionSemGravar()
    {
        var localAtivo = Guid.NewGuid();
        LogarAdministrador(Guid.NewGuid(), localAtivo);
        var vinculo = DefinirVinculoExistente(localAtivo, Perfil.Administrador, administradorPai: true);

        await Assert.ThrowsAsync<PermissaoNegadaException>(
            () =>
                _service.Update(
                    vinculo.Id,
                    new UsuarioLocalRequestDto
                    {
                        UsuarioId = vinculo.UsuarioId,
                        LocalId = localAtivo,
                        Perfil = Perfil.Visualizador,
                    }
                )
        );

        VerificarNenhumaEscrita();
    }

    [Fact]
    public async Task Delete_AdminExcluiVinculoDoAdministradorPai_LancaPermissaoNegadaExceptionSemGravar()
    {
        var localAtivo = Guid.NewGuid();
        LogarAdministrador(Guid.NewGuid(), localAtivo);
        var vinculo = DefinirVinculoExistente(localAtivo, Perfil.Administrador, administradorPai: true);

        await Assert.ThrowsAsync<PermissaoNegadaException>(() => _service.Delete(vinculo.Id));

        VerificarNenhumaEscrita();
    }

    // 404 em vez de 403: não confirma que o vínculo existe em outro Local.
    [Fact]
    public async Task Update_VinculoDeOutroLocal_LancaKeyNotFoundExceptionSemGravar()
    {
        var localAtivo = Guid.NewGuid();
        LogarAdministrador(Guid.NewGuid(), localAtivo);
        DefinirLocalExistente(localAtivo);
        var vinculo = DefinirVinculoExistente(Guid.NewGuid());

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () =>
                _service.Update(
                    vinculo.Id,
                    new UsuarioLocalRequestDto
                    {
                        UsuarioId = vinculo.UsuarioId,
                        LocalId = localAtivo,
                        Perfil = Perfil.Visualizador,
                    }
                )
        );

        VerificarNenhumaEscrita();
    }

    [Fact]
    public async Task Delete_VinculoDeOutroLocal_LancaKeyNotFoundExceptionSemGravar()
    {
        LogarAdministrador(Guid.NewGuid(), Guid.NewGuid());
        var vinculo = DefinirVinculoExistente(Guid.NewGuid());

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.Delete(vinculo.Id));

        VerificarNenhumaEscrita();
    }

    // Conta desativada

    [Fact]
    public async Task Create_UsuarioDesativado_LancaKeyNotFoundExceptionSemGravar()
    {
        var localId = Guid.NewGuid();
        var desativado = Guid.NewGuid();
        LogarSuperAdmin();
        DefinirVinculos(desativado);
        DefinirLocalExistente(localId);
        _usuarioRepository.Setup(r => r.EstaExcluido(desativado)).ReturnsAsync(true);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () =>
                _service.Create(
                    new UsuarioLocalRequestDto
                    {
                        UsuarioId = desativado,
                        LocalId = localId,
                        Perfil = Perfil.Operador,
                    }
                )
        );

        _usuarioLocalRepository.Verify(r => r.Create(It.IsAny<UsuarioLocal>()), Times.Never);
    }

    [Fact]
    public async Task Update_TrocaParaUsuarioDesativado_LancaKeyNotFoundExceptionSemGravar()
    {
        var localId = Guid.NewGuid();
        var desativado = Guid.NewGuid();
        LogarSuperAdmin();
        DefinirVinculos(desativado);
        var vinculo = DefinirVinculoExistente(localId);
        _usuarioRepository.Setup(r => r.EstaExcluido(desativado)).ReturnsAsync(true);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () =>
                _service.Update(
                    vinculo.Id,
                    new UsuarioLocalRequestDto
                    {
                        UsuarioId = desativado,
                        LocalId = localId,
                        Perfil = Perfil.Operador,
                    }
                )
        );

        VerificarNenhumaEscrita();
    }
}
