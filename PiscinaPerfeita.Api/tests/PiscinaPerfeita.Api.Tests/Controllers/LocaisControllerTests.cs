using Microsoft.AspNetCore.Mvc;
using Moq;
using PiscinaPerfeita.Api.Controllers;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers;
using PiscinaPerfeita.Api.Service.Locais;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Controllers;

// Testa o mapeamento de exceções do LocaisController com o service mockado.
// Regra da etapa 0: negação de permissão vira 403, não 401.
public class LocaisControllerTests
{
    private readonly Mock<ILocalService> _service = new();
    private readonly LocaisController _controller;

    public LocaisControllerTests()
    {
        _controller = new LocaisController(_service.Object);
    }

    private static LocalRequestDto DadosLocal() =>
        new()
        {
            Nome = "Condomínio Teste",
            Cidade = "Belo Horizonte",
            Estado = "MG",
            Pais = "Brasil",
        };

    [Fact]
    public async Task Update_ServiceLancaPermissaoNegada_RetornaStatus403()
    {
        _service
            .Setup(s => s.Update(It.IsAny<Guid>(), It.IsAny<LocalRequestDto>()))
            .ThrowsAsync(new PermissaoNegadaException("Somente um SuperAdmin pode alterar ou excluir Locais."));

        var resultado = await _controller.Update(Guid.NewGuid(), DadosLocal());

        var objeto = Assert.IsType<ObjectResult>(resultado.Result);
        Assert.Equal(403, objeto.StatusCode);
    }

    [Fact]
    public async Task Delete_ServiceLancaPermissaoNegada_RetornaStatus403()
    {
        _service
            .Setup(s => s.Delete(It.IsAny<Guid>()))
            .ThrowsAsync(new PermissaoNegadaException("Somente um SuperAdmin pode alterar ou excluir Locais."));

        var resultado = await _controller.Delete(Guid.NewGuid());

        var objeto = Assert.IsType<ObjectResult>(resultado);
        Assert.Equal(403, objeto.StatusCode);
    }

    [Fact]
    public async Task Create_ServiceLancaPermissaoNegada_RetornaStatus403()
    {
        _service
            .Setup(s => s.Create(It.IsAny<LocalRequestDto>()))
            .ThrowsAsync(new PermissaoNegadaException("Somente um SuperAdmin ou um usuário com Perfil Administrador pode criar Locais."));

        var resultado = await _controller.Create(DadosLocal());

        var objeto = Assert.IsType<ObjectResult>(resultado.Result);
        Assert.Equal(403, objeto.StatusCode);
    }

    // Controle: UnauthorizedAccessException pura continua virando 401.
    [Fact]
    public async Task Update_ServiceLancaUnauthorizedAccessException_RetornaUnauthorized()
    {
        _service
            .Setup(s => s.Update(It.IsAny<Guid>(), It.IsAny<LocalRequestDto>()))
            .ThrowsAsync(new UnauthorizedAccessException("Usuário não autenticado no sistema."));

        var resultado = await _controller.Update(Guid.NewGuid(), DadosLocal());

        Assert.IsType<UnauthorizedObjectResult>(resultado.Result);
    }

    private async Task<IActionResult?> ChamarGet(string action, Exception excecao)
    {
        _service.Setup(s => s.Show()).ThrowsAsync(excecao);
        _service.Setup(s => s.GetById(It.IsAny<Guid>())).ThrowsAsync(excecao);

        return action switch
        {
            nameof(LocaisController.Get) => (await _controller.Get()).Result,
            nameof(LocaisController.GetById) => (await _controller.GetById(Guid.NewGuid())).Result,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
    }

    [Theory]
    [InlineData(nameof(LocaisController.Get))]
    [InlineData(nameof(LocaisController.GetById))]
    public async Task Gets_ServiceLancaPermissaoNegada_RetornaStatus403(string action)
    {
        var resultado = await ChamarGet(action, new PermissaoNegadaException("Sem permissão."));

        var objeto = Assert.IsType<ObjectResult>(resultado);
        Assert.Equal(403, objeto.StatusCode);
    }

    [Theory]
    [InlineData(nameof(LocaisController.Get))]
    [InlineData(nameof(LocaisController.GetById))]
    public async Task Gets_ServiceLancaUnauthorizedAccessException_RetornaUnauthorized(string action)
    {
        var resultado = await ChamarGet(
            action,
            new UnauthorizedAccessException("Usuário não autenticado no sistema.")
        );

        Assert.IsType<UnauthorizedObjectResult>(resultado);
    }
}
