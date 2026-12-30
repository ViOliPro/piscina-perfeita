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
}
