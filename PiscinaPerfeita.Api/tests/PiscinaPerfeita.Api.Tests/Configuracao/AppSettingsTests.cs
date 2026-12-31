using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Configuracao;

// O e-mail aparece na configuração e no texto público. Se só um deles mudar, a conta de
// demonstração perde a proteção ou a mensagem de erro indica um contato errado.
public class AppSettingsTests
{
    private static readonly string Raiz = LocalizarRaiz();

    private static readonly IConfiguration Configuracao = new ConfigurationBuilder()
        .AddJsonFile(Path.Combine(Raiz, "PiscinaPerfeita.Api", "src", "appsettings.json"))
        .Build();

    private static string LocalizarRaiz()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta != null && !Directory.Exists(Path.Combine(pasta.FullName, "Docs")))
            pasta = pasta.Parent;
        return pasta?.FullName
            ?? throw new DirectoryNotFoundException("Raiz do repositório não encontrada.");
    }

    private static string Extrair(string arquivo, string padrao)
    {
        var achado = Regex.Match(File.ReadAllText(Path.Combine(Raiz, arquivo)), padrao);
        Assert.True(achado.Success, $"E-mail não encontrado em {arquivo}.");
        return achado.Groups[1].Value;
    }

    [Fact]
    public void ContaDemonstracaoEmail_AppSettings_IgualAoDoReadme()
    {
        var doReadme = Extrair("README.md", @"usuário `([^`\s]+@[^`\s]+)`");

        Assert.Equal(doReadme, Configuracao["ContaDemonstracao:Email"]);
    }

    [Fact]
    public void ContatoEmailSuporte_AppSettings_IgualAoDaPoliticaDePrivacidade()
    {
        var daPolitica = Extrair(
            Path.Combine("Docs", "Politica de Privacidade.md"),
            @"\*\*Contato:\*\*\s*(\S+@\S+)"
        );

        Assert.Equal(daPolitica, Configuracao["Contato:EmailSuporte"]);
    }
}
