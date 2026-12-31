using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using PiscinaPerfeita.Api.Controllers;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Controllers;

// RateLimitConfigTests prova as políticas; aqui, que as actions reais as usam.
public class AccountControllerRateLimitTests
{
    [Theory]
    [InlineData(nameof(AccountController.Login), "login")]
    [InlineData(nameof(AccountController.EsqueciSenha), "auth-sensitive")]
    [InlineData(nameof(AccountController.RedefinirSenha), "auth-sensitive")]
    [InlineData(nameof(AccountController.CompletarConvite), "auth-sensitive")]
    [InlineData(nameof(AccountController.GoogleLogin), "auth-sensitive")]
    [InlineData(nameof(AccountController.GoogleCompletarConvite), "auth-sensitive")]
    [InlineData(nameof(AccountController.Refresh), "auth-sensitive")]
    public void Action_Sensivel_UsaPoliticaDeRateLimitEsperada(string action, string politica)
    {
        var atributo = typeof(AccountController)
            .GetMethod(action)!
            .GetCustomAttribute<EnableRateLimitingAttribute>();

        Assert.Equal(politica, atributo?.PolicyName);
    }

    // Pega uma action anônima nova criada sem rate limit.
    [Fact]
    public void Actions_Anonimas_TodasTemRateLimit()
    {
        var semLimite = typeof(AccountController)
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttribute<AllowAnonymousAttribute>() != null)
            .Where(m => m.GetCustomAttribute<EnableRateLimitingAttribute>() == null)
            .Select(m => m.Name);

        Assert.Empty(semLimite);
    }
}
