using Microsoft.Extensions.Configuration;
using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository;
using PiscinaPerfeita.Api.Repository.Locais;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Repository.UsuariosLocal;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.Email;
using PiscinaPerfeita.Api.Service.Usuarios;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Usuarios;

// Usuário novo entra por convite, e o convite de um Administrador vale só para o Local dele.
public class UsuarioServiceConviteTests
{
    private const string Email = "convidado@example.com";

    private readonly Mock<IUsuarioRepository> _usuarioRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly Mock<IEmailService> _email = new();
    private readonly Guid _adminId = Guid.NewGuid();
    private readonly Guid _localDoAdmin = Guid.NewGuid();
    private readonly UsuarioService _service;

    public UsuarioServiceConviteTests()
    {
        _user
            .Setup(u => u.GetCurrentUser())
            .ReturnsAsync(
                new CurrentUser
                {
                    UserId = _adminId,
                    LocalId = _localDoAdmin,
                    Role = Role.Usuario,
                    Perfil = Perfil.Administrador,
                }
            );

        _service = new UsuarioService(
            _usuarioRepository.Object,
            _user.Object,
            new Mock<IUsuarioLocalRepository>().Object,
            new Mock<ILocalRepository>().Object,
            new Mock<IConfiguration>().Object,
            _email.Object,
            new Mock<IUnitOfWork>().Object,
            new Mock<IRefreshTokenRepository>().Object,
            new Mock<IAuditService>().Object
        );
    }

    [Fact]
    public async Task CriarConvite_AdminInformaOutroLocal_ConvidaParaOProprioLocal()
    {
        await _service.CriarConvite(
            new ConviteRequestDto
            {
                Email = Email,
                Role = Role.Usuario,
                Perfil = Perfil.Operador,
                LocalId = Guid.NewGuid(),
            }
        );

        _usuarioRepository.Verify(
            r =>
                r.CriarConvite(
                    It.Is<ConviteToken>(c =>
                        c.LocalId == _localDoAdmin
                        && c.Email == Email
                        && c.CriadoPorId == _adminId
                        && !c.CriadoPorSuperAdmin
                    )
                ),
            Times.Once
        );
        _usuarioRepository.Verify(r => r.CriarConvite(It.IsAny<ConviteToken>()), Times.Once);
    }

    [Fact]
    public async Task CriarConvite_EmailJaCadastrado_LancaInvalidOperationExceptionSemCriarConvite()
    {
        _usuarioRepository
            .Setup(r => r.GetByEmail(Email))
            .ReturnsAsync(new Usuario { Id = Guid.NewGuid(), Email = Email });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () =>
                _service.CriarConvite(
                    new ConviteRequestDto
                    {
                        Email = Email,
                        Role = Role.Usuario,
                        Perfil = Perfil.Operador,
                    }
                )
        );

        _usuarioRepository.Verify(r => r.CriarConvite(It.IsAny<ConviteToken>()), Times.Never);
        _email.Verify(
            e => e.EnviarConviteAsync(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
    }

    [Theory]
    [InlineData(Perfil.Administrador, Perfil.Administrador)]
    [InlineData(Perfil.Operador, Perfil.Operador)]
    [InlineData(null, Perfil.Visualizador)]
    public async Task CriarConvite_Administrador_RespeitaOPerfilPedido(
        Perfil? perfil,
        Perfil esperado
    )
    {
        await _service.CriarConvite(
            new ConviteRequestDto
            {
                Email = Email,
                Role = Role.Usuario,
                Perfil = perfil,
            }
        );

        _usuarioRepository.Verify(
            r => r.CriarConvite(It.Is<ConviteToken>(c => c.Perfil == esperado)),
            Times.Once
        );
        _email.Verify(e => e.EnviarConviteAsync(Email, It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task CriarConvite_AdministradorConvidaSuperAdmin_LancaInvalidOperationExceptionSemCriarConvite()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(
            () =>
                _service.CriarConvite(
                    new ConviteRequestDto { Email = Email, Role = Role.SuperAdmin }
                )
        );

        _usuarioRepository.Verify(r => r.CriarConvite(It.IsAny<ConviteToken>()), Times.Never);
        _email.Verify(
            e => e.EnviarConviteAsync(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
    }
}
