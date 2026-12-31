using Microsoft.Extensions.Configuration;
using PiscinaPerfeita.Api.Helpers;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Helpers;

public class ContaDemonstracaoTests
{
    private static IConfiguration Configurar(string? email) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?> { ["ContaDemonstracao:Email"] = email }
            )
            .Build();

    [Theory]
    [InlineData("demo@example.com", "demo@example.com", true)]
    [InlineData("demo@example.com", "DEMO@Example.com", true)]
    [InlineData("DEMO@Example.com", "demo@example.com", true)]
    [InlineData("  demo@example.com ", "demo@example.com", true)]
    [InlineData("demo@example.com", " demo@example.com  ", true)]
    [InlineData("demo@example.com", "outra@example.com", false)]
    [InlineData("demo@example.com", "demo@example.com.br", false)]
    [InlineData("demo@example.com", null, false)]
    [InlineData("demo@example.com", "", false)]
    public void EhContaDemonstracao_ComConfiguracao_ComparaSemMaiusculasNemEspacos(
        string configurado,
        string? email,
        bool esperado
    )
    {
        Assert.Equal(esperado, Configurar(configurado).EhContaDemonstracao(email));
    }

    // Conta sem e-mail não pode coincidir com a configuração que falta.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void EhContaDemonstracao_ConfiguracaoVazia_NaoProtegeNinguem(string? configurado)
    {
        var config = Configurar(configurado);

        foreach (var email in new[] { null, "", "  ", "demo@example.com" })
            Assert.False(config.EhContaDemonstracao(email));
    }

    [Fact]
    public void EhContaDemonstracao_ChaveAusente_NaoProtegeNinguem()
    {
        var config = new ConfigurationBuilder().Build();

        Assert.False(config.EhContaDemonstracao(null));
        Assert.False(config.EhContaDemonstracao("demo@example.com"));
    }
}
