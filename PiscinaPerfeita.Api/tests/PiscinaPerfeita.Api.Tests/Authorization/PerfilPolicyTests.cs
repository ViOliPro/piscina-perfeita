using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Options;
using PiscinaPerfeita.Api.Authorization;
using PiscinaPerfeita.Api.Controllers;
using PiscinaPerfeita.Api.Models;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Authorization;

// Testa a política pelo próprio PerfilPolicyProvider e PerfilHandler, sem subir a API.
public class PerfilPolicyTests
{
    private static PerfilPolicyProvider CriarProvider() =>
        new(Options.Create(new AuthorizationOptions()));

    private static ClaimsPrincipal UsuarioComPerfil(string perfil) =>
        new(new ClaimsIdentity(new[] { new Claim("perfil", perfil) }, "teste"));

    private static async Task<AuthorizationHandlerContext> AvaliarAsync(
        string nomePolitica,
        ClaimsPrincipal usuario
    )
    {
        var policy = await CriarProvider().GetPolicyAsync(nomePolitica);
        var contexto = new AuthorizationHandlerContext(policy!.Requirements, usuario, null);

        // A política também exige usuário autenticado (DenyAnonymousAuthorizationRequirement).
        // Na API quem avalia esse requisito é o PassThroughAuthorizationHandler, registrado
        // pelo AddAuthorization; sem ele, HasSucceeded seria sempre falso.
        await new PassThroughAuthorizationHandler().HandleAsync(contexto);
        await new PerfilHandler().HandleAsync(contexto);

        return contexto;
    }

    [Fact]
    public async Task GetPolicyAsync_GerenciarUsuario_ExigeApenasAdministrador()
    {
        var policy = await CriarProvider().GetPolicyAsync(Policies.GerenciarUsuario);

        var requisito = policy!.Requirements.OfType<PerfilRequirement>().Single();
        Assert.Equal(new[] { Perfil.Administrador }, requisito.PerfisPermitidos);
    }

    [Fact]
    public async Task GerenciarUsuario_PerfilVisualizador_NaoAutoriza()
    {
        var contexto = await AvaliarAsync(
            Policies.GerenciarUsuario,
            UsuarioComPerfil(nameof(Perfil.Visualizador))
        );

        Assert.False(contexto.HasSucceeded);
    }

    // Controle: garante que o teste acima não passa só porque o handler nunca autoriza.
    [Fact]
    public async Task GerenciarUsuario_PerfilAdministrador_Autoriza()
    {
        var contexto = await AvaliarAsync(
            Policies.GerenciarUsuario,
            UsuarioComPerfil(nameof(Perfil.Administrador))
        );

        Assert.True(contexto.HasSucceeded);
    }

    [Fact]
    public void Get_ListagemDeUsuarios_ExigePoliticaGerenciarUsuario()
    {
        var metodo = typeof(UsuariosController).GetMethod(
            nameof(UsuariosController.Get),
            Type.EmptyTypes
        );

        var atributo = metodo!.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false)
            .Cast<AuthorizeAttribute>()
            .Single();
        Assert.Equal(Policies.GerenciarUsuario, atributo.Policy);
    }

    // Auditoria expõe IP e e-mail: só Administrador e SuperAdmin.
    [Theory]
    [InlineData(Perfil.Administrador, true)]
    [InlineData(Perfil.Operador, false)]
    [InlineData(Perfil.Visualizador, false)]
    public async Task VisualizarAuditoria_PorPerfil_AutorizaSomenteAdministrador(
        Perfil perfil,
        bool autoriza
    )
    {
        var contexto = await AvaliarAsync(
            Policies.VisualizarAuditoria,
            UsuarioComPerfil(perfil.ToString())
        );

        Assert.Equal(autoriza, contexto.HasSucceeded);
    }

    // Sem perfil no token: quem autoriza é o papel SuperAdmin.
    [Fact]
    public async Task VisualizarAuditoria_SuperAdmin_Autoriza()
    {
        var superAdmin = new ClaimsPrincipal(
            new ClaimsIdentity(
                new[] { new Claim(ClaimTypes.Role, nameof(Role.SuperAdmin)) },
                "teste"
            )
        );

        var contexto = await AvaliarAsync(Policies.VisualizarAuditoria, superAdmin);

        Assert.True(contexto.HasSucceeded);
    }

    [Fact]
    public void List_AuditLogs_ExigePoliticaVisualizarAuditoria()
    {
        var atributo = typeof(AuditLogsController)
            .GetMethod(nameof(AuditLogsController.List))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false)
            .Cast<AuthorizeAttribute>()
            .Single();

        Assert.Equal(Policies.VisualizarAuditoria, atributo.Policy);
    }

    // Excluir a própria conta não depende do perfil no Local.
    [Theory]
    [InlineData(Perfil.Administrador)]
    [InlineData(Perfil.Operador)]
    [InlineData(Perfil.Visualizador)]
    public async Task DeleteMeuPerfil_QualquerPerfil_Autoriza(Perfil perfil)
    {
        var contexto = await AvaliarAsync(
            Policies.DeleteMeuPerfil,
            UsuarioComPerfil(perfil.ToString())
        );

        Assert.True(contexto.HasSucceeded);
    }
}
