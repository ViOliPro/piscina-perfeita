using Moq;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Piscinas;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.Piscinas;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Piscinas;

// Regra da etapa 0: o responsável pela piscina é quem a cadastra, e editar não o troca.
public class PiscinaServiceTests
{
    private readonly Mock<IPiscinaRepository> _piscinaRepository = new();
    private readonly Mock<IUsuarioRepository> _usuarioRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly Mock<IAuditService> _audit = new();
    private readonly PiscinaService _service;
    private AuditEntry? _auditoria;

    public PiscinaServiceTests()
    {
        _audit
            .Setup(a => a.WriteAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AuditEntry entry, CancellationToken _) => _auditoria = entry)
            .Returns(Task.CompletedTask);

        _service = new PiscinaService(
            _piscinaRepository.Object,
            _usuarioRepository.Object,
            _user.Object,
            _audit.Object
        );
    }

    private static PiscinaRequestDto DadosPiscina() =>
        new()
        {
            Nome = "Piscina adulto",
            VolumeLitros = 50000m,
            ProfundidadeMedia = 1.4m,
        };

    private void LogarUsuario(Guid usuarioId, string nome)
    {
        _user.Setup(u => u.GetUserId()).Returns(usuarioId);
        _user
            .Setup(u => u.GetCurrentUser())
            .ReturnsAsync(new CurrentUser { UserId = usuarioId, Perfil = Perfil.Administrador });
        _usuarioRepository
            .Setup(r => r.GetById(usuarioId))
            .ReturnsAsync(new Usuario { Id = usuarioId, Nome = nome });
    }

    // O payload é um tipo anônimo da API, por isso a leitura por reflexão.
    private object? UsuarioIdDaAuditoria() =>
        _auditoria?.Payload?.GetType().GetProperty("usuarioId")?.GetValue(_auditoria.Payload);

    [Fact]
    public async Task Create_UsuarioLogado_GravaUsuarioLogadoComoResponsavel()
    {
        var logadoId = Guid.NewGuid();
        LogarUsuario(logadoId, "Quem cadastra");

        var resultado = await _service.Create(DadosPiscina());

        _piscinaRepository.Verify(
            r => r.Create(It.Is<Piscina>(p => p.UsuarioId == logadoId)),
            Times.Once
        );
        Assert.Equal(logadoId, resultado.UsuarioPiscina?.Id);
        Assert.Equal(logadoId, UsuarioIdDaAuditoria());
    }

    [Fact]
    public async Task Update_PorOutroUsuario_PreservaResponsavelOriginal()
    {
        var piscinaId = Guid.NewGuid();
        var responsavel = new NomeIdDto(Guid.NewGuid(), "Responsável original");
        LogarUsuario(Guid.NewGuid(), "Quem edita");
        _piscinaRepository
            .Setup(r => r.GetById(piscinaId))
            .ReturnsAsync(
                new PiscinaResponseDto
                {
                    Id = piscinaId,
                    Nome = "Nome antigo",
                    UsuarioPiscina = responsavel,
                }
            );

        var resultado = await _service.Update(piscinaId, DadosPiscina());

        _piscinaRepository.Verify(
            r =>
                r.Update(
                    piscinaId,
                    It.Is<Piscina>(p =>
                        p.UsuarioId == responsavel.Id && p.Nome == "Piscina adulto"
                    )
                ),
            Times.Once
        );
        Assert.Equal(responsavel, resultado.UsuarioPiscina);
        Assert.Equal(responsavel.Id, UsuarioIdDaAuditoria());
    }

    [Fact]
    public async Task Update_PiscinaSemResponsavel_LancaInvalidOperationExceptionSemGravar()
    {
        var piscinaId = Guid.NewGuid();
        LogarUsuario(Guid.NewGuid(), "Quem edita");
        _piscinaRepository
            .Setup(r => r.GetById(piscinaId))
            .ReturnsAsync(new PiscinaResponseDto { Id = piscinaId, Nome = "Sem responsável" });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.Update(piscinaId, DadosPiscina())
        );

        _piscinaRepository.Verify(
            r => r.Update(It.IsAny<Guid>(), It.IsAny<Piscina>()),
            Times.Never
        );
    }
}
