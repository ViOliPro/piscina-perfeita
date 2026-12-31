using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Net.Http.Headers;
using Moq;
using PiscinaPerfeita.Api.Authorization;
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
        )
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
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

    // POST me/excluir

    // Sem SameSite=None e Secure, o navegador ignora o Set-Cookie vindo de outro site; com
    // outro Path, apagaria um cookie diferente do criado no login.
    [Fact]
    public async Task ExcluirMinhaConta_Sucesso_RetornaNoContentEApagaCookieDeSessao()
    {
        var dto = new ExcluirMinhaContaRequestDto { Senha = "SenhaDeTeste1" };

        var resultado = await _controller.ExcluirMinhaConta(dto);

        Assert.IsType<NoContentResult>(resultado);
        _service.Verify(s => s.ExcluirMinhaConta(dto), Times.Once);
        var cookie = SetCookieHeaderValue.Parse(
            Assert.Single(_controller.Response.Headers.SetCookie)
        );
        Assert.Equal("pp_refresh", cookie.Name.Value);
        Assert.Equal(string.Empty, cookie.Value.Value);
        Assert.Equal(DateTimeOffset.UnixEpoch, cookie.Expires);
        Assert.Equal("/api/account", cookie.Path.Value);
        Assert.True(cookie.Secure);
        Assert.True(cookie.HttpOnly);
        Assert.Equal(Microsoft.Net.Http.Headers.SameSiteMode.None, cookie.SameSite);
    }

    public static TheoryData<Exception, int> ExcecoesDoExcluirMinhaConta() =>
        new()
        {
            // 400, e nunca 401, que o front trata como sessão expirada.
            { new InvalidOperationException("Senha incorreta."), 400 },
            { new KeyNotFoundException("Usuário não encontrado."), 404 },
            { new PermissaoNegadaException("Esta é a conta de demonstração."), 403 },
        };

    [Theory]
    [MemberData(nameof(ExcecoesDoExcluirMinhaConta), DisableDiscoveryEnumeration = true)]
    public async Task ExcluirMinhaConta_ServiceLancaExcecao_RetornaStatusEMantemCookie(
        Exception excecao,
        int status
    )
    {
        _service
            .Setup(s => s.ExcluirMinhaConta(It.IsAny<ExcluirMinhaContaRequestDto>()))
            .ThrowsAsync(excecao);

        var resultado = await _controller.ExcluirMinhaConta(new ExcluirMinhaContaRequestDto());

        VerificarStatus(status, resultado);
        var corpo = JsonSerializer.SerializeToElement(((ObjectResult)resultado).Value);
        Assert.Equal(excecao.Message, corpo.GetProperty("message").GetString());
        Assert.False(_controller.Response.Headers.ContainsKey(HeaderNames.SetCookie));
    }

    [Fact]
    public void ExcluirMinhaConta_Metadados_PostComPoliticaERateLimitDeLogin()
    {
        var metodo = typeof(UsuariosController).GetMethod(
            nameof(UsuariosController.ExcluirMinhaConta)
        )!;

        Assert.Equal("me/excluir", metodo.GetCustomAttribute<HttpPostAttribute>()?.Template);
        Assert.Equal(
            Policies.DeleteMeuPerfil,
            metodo.GetCustomAttribute<AuthorizeAttribute>()?.Policy
        );
        Assert.Equal("login", metodo.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
        Assert.Null(metodo.GetCustomAttribute<AllowAnonymousAttribute>());
    }

    // 401 faria o front encerrar a sessão da conta de demonstração.
    [Fact]
    public async Task AtualizarMeuPerfil_PermissaoNegada_Retorna403ComMensagem()
    {
        const string mensagem = "Esta é a conta de demonstração.";
        _service
            .Setup(s => s.UpdateMyProfileAsync(It.IsAny<UsuarioRequestUpdateDto>()))
            .ThrowsAsync(new PermissaoNegadaException(mensagem));

        var resultado = await _controller.AtualizarMeuPerfil(new UsuarioRequestUpdateDto());

        VerificarStatus(403, resultado);
        var corpo = JsonSerializer.SerializeToElement(((ObjectResult)resultado).Value);
        Assert.Equal(mensagem, corpo.GetProperty("message").GetString());
    }
}
