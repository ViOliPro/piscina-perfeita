using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Moq;
using PiscinaPerfeita.Api.Controllers;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Helpers;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Service.Usuarios;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Controllers;

// Mapeamento de exceções do UsuariosController, com o service mockado.
public class UsuariosControllerTests
{
    private readonly Mock<IUsuarioService> _service = new();
    private readonly UsuariosController _controller;

    public UsuariosControllerTests()
    {
        _controller = new UsuariosController(
            _service.Object,
            new Mock<IAuthenticatedUser>().Object
        );
    }

    public static TheoryData<Exception, int> ExcecoesDePermissao() =>
        new()
        {
            { new PermissaoNegadaException("Sem permissão."), 403 },
            { new UnauthorizedAccessException("Usuário não autenticado no sistema."), 401 },
        };

    public static TheoryData<Exception, int> ExcecoesDoDelete()
    {
        var dados = ExcecoesDePermissao();
        dados.Add(new InvalidOperationException("Você não pode desativar a própria conta."), 400);
        dados.Add(new KeyNotFoundException("Usuário não encontrado."), 404);
        return dados;
    }

    private static void VerificarStatus(int esperado, IActionResult? resultado) =>
        Assert.Equal(esperado, Assert.IsAssignableFrom<ObjectResult>(resultado).StatusCode);

    [Fact]
    public async Task Delete_Sucesso_RetornaNoContent()
    {
        var id = Guid.NewGuid();

        var resultado = await _controller.Delete(id);

        Assert.IsType<NoContentResult>(resultado);
        _service.Verify(s => s.Delete(id), Times.Once);
    }

    [Theory]
    [MemberData(nameof(ExcecoesDoDelete), DisableDiscoveryEnumeration = true)]
    public async Task Delete_ServiceLancaExcecao_RetornaStatusCorrespondente(
        Exception excecao,
        int status
    )
    {
        _service.Setup(s => s.Delete(It.IsAny<Guid>())).ThrowsAsync(excecao);

        VerificarStatus(status, await _controller.Delete(Guid.NewGuid()));
    }

    [Theory]
    [MemberData(nameof(ExcecoesDePermissao), DisableDiscoveryEnumeration = true)]
    public async Task GetById_ServiceLancaExcecao_RetornaStatusCorrespondente(
        Exception excecao,
        int status
    )
    {
        _service.Setup(s => s.GetById(It.IsAny<Guid>())).ThrowsAsync(excecao);

        VerificarStatus(status, (await _controller.GetById(Guid.NewGuid())).Result);
    }

    [Theory]
    [MemberData(nameof(ExcecoesDePermissao), DisableDiscoveryEnumeration = true)]
    public async Task Update_ServiceLancaExcecao_RetornaStatusCorrespondente(
        Exception excecao,
        int status
    )
    {
        _service
            .Setup(s => s.Update(It.IsAny<Guid>(), It.IsAny<UsuarioRequestUpdateDto>()))
            .ThrowsAsync(excecao);

        VerificarStatus(
            status,
            await _controller.Update(Guid.NewGuid(), new UsuarioRequestUpdateDto())
        );
    }

    // O front mostra a mensagem que vem em "message".
    [Fact]
    public async Task Update_PermissaoNegada_Retorna403ComMensagem()
    {
        const string mensagem = "Você não pode trocar a senha de outra pessoa.";
        _service
            .Setup(s => s.Update(It.IsAny<Guid>(), It.IsAny<UsuarioRequestUpdateDto>()))
            .ThrowsAsync(new PermissaoNegadaException(mensagem));

        var resultado = await _controller.Update(Guid.NewGuid(), new UsuarioRequestUpdateDto());

        var objeto = Assert.IsType<ObjectResult>(resultado);
        Assert.Equal(403, objeto.StatusCode);
        var corpo = JsonSerializer.SerializeToElement(objeto.Value);
        Assert.Equal(mensagem, corpo.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Create_PermissaoNegada_Retorna403ComMensagem()
    {
        const string mensagem = "Somente o SuperAdmin pode criar uma conta com senha.";
        _service
            .Setup(s => s.Create(It.IsAny<UsuarioRequestDto>()))
            .ThrowsAsync(new PermissaoNegadaException(mensagem));

        var resultado = await _controller.Create(new UsuarioRequestDto());

        var objeto = Assert.IsType<ObjectResult>(resultado.Result);
        Assert.Equal(403, objeto.StatusCode);
        var corpo = JsonSerializer.SerializeToElement(objeto.Value);
        Assert.Equal(mensagem, corpo.GetProperty("message").GetString());
    }
}
