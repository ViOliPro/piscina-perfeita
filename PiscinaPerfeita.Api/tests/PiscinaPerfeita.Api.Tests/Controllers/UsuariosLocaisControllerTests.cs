using Microsoft.AspNetCore.Mvc;
using Moq;
using PiscinaPerfeita.Api.Controllers;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Helpers;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Service.UsuariosLocal;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Controllers;

// Testa o mapeamento de exceções do UsuariosLocaisController com o service mockado.
// Regra da etapa 0: negação de permissão vira 403; UnauthorizedAccessException comum segue 401.
public class UsuariosLocaisControllerTests
{
    private readonly Mock<IUsuarioLocalService> _service = new();
    private readonly UsuariosLocaisController _controller;

    public UsuariosLocaisControllerTests()
    {
        _controller = new UsuariosLocaisController(_service.Object);
    }

    private static UsuarioLocalRequestDto DadosVinculo() =>
        new() { UsuarioId = Guid.NewGuid(), Perfil = Perfil.Operador };

    [Fact]
    public async Task Create_ServiceLancaPermissaoNegada_RetornaStatus403()
    {
        _service
            .Setup(s => s.Create(It.IsAny<UsuarioLocalRequestDto>()))
            .ThrowsAsync(new PermissaoNegadaException("Só é possível vincular diretamente um usuário que já faz parte de outro Local seu."));

        var resultado = await _controller.Create(DadosVinculo());

        var objeto = Assert.IsType<ObjectResult>(resultado.Result);
        Assert.Equal(403, objeto.StatusCode);
    }

    // Controle: UnauthorizedAccessException pura (usuário não autenticado) continua 401.
    [Fact]
    public async Task Create_ServiceLancaUnauthorizedAccessException_RetornaUnauthorized()
    {
        _service
            .Setup(s => s.Create(It.IsAny<UsuarioLocalRequestDto>()))
            .ThrowsAsync(new UnauthorizedAccessException("Usuário não autenticado no sistema."));

        var resultado = await _controller.Create(DadosVinculo());

        Assert.IsType<UnauthorizedObjectResult>(resultado.Result);
    }

    [Fact]
    public async Task Update_ServiceLancaPermissaoNegada_RetornaStatus403()
    {
        _service
            .Setup(s => s.Update(It.IsAny<Guid>(), It.IsAny<UsuarioLocalRequestDto>()))
            .ThrowsAsync(new PermissaoNegadaException("Só é possível vincular diretamente um usuário que já faz parte de outro Local seu."));

        var resultado = await _controller.Update(Guid.NewGuid(), DadosVinculo());

        var objeto = Assert.IsType<ObjectResult>(resultado.Result);
        Assert.Equal(403, objeto.StatusCode);
    }

    [Fact]
    public async Task Delete_ServiceLancaPermissaoNegada_RetornaStatus403()
    {
        _service
            .Setup(s => s.Delete(It.IsAny<Guid>()))
            .ThrowsAsync(new PermissaoNegadaException("Somente o SuperAdmin pode alterar ou remover o vínculo do Administrador responsável por este Local."));

        var resultado = await _controller.Delete(Guid.NewGuid());

        var objeto = Assert.IsType<ObjectResult>(resultado);
        Assert.Equal(403, objeto.StatusCode);
    }

    [Fact]
    public async Task Delete_ServiceLancaUnauthorizedAccessException_RetornaUnauthorized()
    {
        _service
            .Setup(s => s.Delete(It.IsAny<Guid>()))
            .ThrowsAsync(new UnauthorizedAccessException("Usuário não autenticado no sistema."));

        var resultado = await _controller.Delete(Guid.NewGuid());

        Assert.IsType<UnauthorizedObjectResult>(resultado);
    }

    private async Task<IActionResult?> ChamarGet(string action, Exception excecao)
    {
        _service.Setup(s => s.Show()).ThrowsAsync(excecao);
        _service.Setup(s => s.GetMeusLocais()).ThrowsAsync(excecao);
        _service.Setup(s => s.GetByUsuario(It.IsAny<Guid>())).ThrowsAsync(excecao);
        _service.Setup(s => s.GetById(It.IsAny<Guid>())).ThrowsAsync(excecao);

        var id = Guid.NewGuid();
        return action switch
        {
            nameof(UsuariosLocaisController.Get) => (await _controller.Get()).Result,
            nameof(UsuariosLocaisController.GetMeus) => (await _controller.GetMeus()).Result,
            nameof(UsuariosLocaisController.GetByUsuario) =>
                (await _controller.GetByUsuario(id)).Result,
            nameof(UsuariosLocaisController.GetById) => (await _controller.GetById(id)).Result,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        };
    }

    [Theory]
    [InlineData(nameof(UsuariosLocaisController.Get))]
    [InlineData(nameof(UsuariosLocaisController.GetMeus))]
    [InlineData(nameof(UsuariosLocaisController.GetByUsuario))]
    [InlineData(nameof(UsuariosLocaisController.GetById))]
    public async Task Gets_ServiceLancaPermissaoNegada_RetornaStatus403(string action)
    {
        var resultado = await ChamarGet(action, new PermissaoNegadaException("Sem permissão."));

        var objeto = Assert.IsType<ObjectResult>(resultado);
        Assert.Equal(403, objeto.StatusCode);
    }

    [Theory]
    [InlineData(nameof(UsuariosLocaisController.Get))]
    [InlineData(nameof(UsuariosLocaisController.GetMeus))]
    [InlineData(nameof(UsuariosLocaisController.GetByUsuario))]
    [InlineData(nameof(UsuariosLocaisController.GetById))]
    public async Task Gets_ServiceLancaUnauthorizedAccessException_RetornaUnauthorized(string action)
    {
        var resultado = await ChamarGet(
            action,
            new UnauthorizedAccessException("Usuário não autenticado no sistema.")
        );

        Assert.IsType<UnauthorizedObjectResult>(resultado);
    }
}
