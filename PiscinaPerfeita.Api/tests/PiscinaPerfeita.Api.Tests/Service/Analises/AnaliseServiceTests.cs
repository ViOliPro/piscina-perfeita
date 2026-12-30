using Moq;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Analises;
using PiscinaPerfeita.Api.Repository.Piscinas;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Service.Analises;
using PiscinaPerfeita.Api.Service.Audit;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Analises;

// Regra da etapa 0: o responsável pela análise é sempre o usuário autenticado.
public class AnaliseServiceTests
{
    private readonly Mock<IAnaliseRepository> _analiseRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly Mock<IUsuarioRepository> _usuarioRepository = new();
    private readonly Mock<IPiscinaRepository> _piscinaRepository = new();
    private readonly Mock<IAuditService> _audit = new();
    private readonly AnaliseService _service;

    public AnaliseServiceTests()
    {
        _service = new AnaliseService(
            _analiseRepository.Object,
            _user.Object,
            _usuarioRepository.Object,
            _piscinaRepository.Object,
            _audit.Object
        );
    }

    [Fact]
    public async Task Create_DtoSemUsuarioId_AtribuiAnaliseAoUsuarioAutenticado()
    {
        var usuarioAutenticado = Guid.NewGuid();
        var piscinaId = Guid.NewGuid();

        _user.Setup(u => u.GetUserId()).Returns(usuarioAutenticado);
        _piscinaRepository
            .Setup(r => r.GetById(piscinaId))
            .ReturnsAsync(new PiscinaResponseDto { Id = piscinaId, Nome = "Piscina Teste" });
        _usuarioRepository
            .Setup(r => r.GetById(usuarioAutenticado))
            .ReturnsAsync(new Usuario { Id = usuarioAutenticado, Nome = "Operador" });

        Analise? analiseGravada = null;
        _analiseRepository
            .Setup(r => r.Create(It.IsAny<Analise>()))
            .Callback<Analise>(a => analiseGravada = a)
            .Returns(Task.CompletedTask);

        var dto = new AnaliseRequestDto { PiscinaId = piscinaId, Ph = 7.2m, CloroLivre = 1.5m };

        await _service.Create(dto);

        _user.Verify(u => u.GetUserId(), Times.AtLeastOnce);
        Assert.NotNull(analiseGravada);
        Assert.Equal(usuarioAutenticado, analiseGravada!.UsuarioId);
    }
}
