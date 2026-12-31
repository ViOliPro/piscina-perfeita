using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using PiscinaPerfeita.Api.Extension;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Extension;

// Usa AddForwardedHeadersConfig e AddRateLimitConfig reais num servidor em memória.
// Prova a nossa configuração: a chave do limite é CF-Connecting-IP. NÃO prova que o header
// chega à API em produção; isso se confirma nos AuditLogs após o deploy.
// O pipeline é montado aqui; a ordem dos middlewares em Program.cs não é coberta.
//
// A janela de 1 minuto começa na primeira requisição de cada IP, não no minuto do relógio,
// e cada teste sobe o próprio host. Por isso não há virada de janela no meio do teste.
public class RateLimitConfigTests
{
    private const string Login = "/login";
    private const string AuthSensitive = "/auth-sensitive";
    private const int LimiteLogin = 5;
    private const int LimiteAuthSensitive = 10;
    private const string IpCliente = "203.0.113.10";
    private const string OutroIpCliente = "203.0.113.20";

    // IPs internos do proxy, como os 10.x que apareciam em produção.
    private const string IpConexao = "10.0.0.1";
    private const string OutroIpConexao = "10.0.0.2";

    // Ambiente explícito: o do host pode ser trocado por ASPNETCORE_ENVIRONMENT, e em
    // Development os limites são outros.
    private static IHostEnvironment Ambiente(string nome)
    {
        var ambiente = new Mock<IHostEnvironment>();
        ambiente.SetupGet(a => a.EnvironmentName).Returns(nome);
        return ambiente.Object;
    }

    private static async Task<IHost> CriarHost() =>
        await new HostBuilder()
            .ConfigureWebHost(web =>
                web.UseTestServer()
                    .ConfigureServices(
                        services =>
                        {
                            services.AddRouting();
                            services.AddForwardedHeadersConfig();
                            services.AddRateLimitConfig(Ambiente(Environments.Production));
                        }
                    )
                    .Configure(app =>
                    {
                        app.UseForwardedHeaders();
                        app.UseRouting();
                        app.UseRateLimiter();
                        app.UseEndpoints(endpoints =>
                        {
                            endpoints
                                .MapPost(Login, () => Results.Ok())
                                .RequireRateLimiting("login");
                            endpoints
                                .MapPost(AuthSensitive, () => Results.Ok())
                                .RequireRateLimiting("auth-sensitive");
                        });
                    })
            )
            .StartAsync();

    private static async Task<int> Enviar(
        IHost host,
        string rota,
        string? cfConnectingIp,
        string? forwardedFor = null,
        string conexao = IpConexao
    )
    {
        var contexto = await host.GetTestServer()
            .SendAsync(c =>
            {
                c.Request.Method = HttpMethods.Post;
                c.Request.Path = rota;
                c.Connection.RemoteIpAddress = IPAddress.Parse(conexao);
                if (cfConnectingIp != null)
                    c.Request.Headers["CF-Connecting-IP"] = cfConnectingIp;
                if (forwardedFor != null)
                    c.Request.Headers["X-Forwarded-For"] = forwardedFor;
            });
        return contexto.Response.StatusCode;
    }

    [Theory]
    [InlineData(Login, LimiteLogin)]
    [InlineData(AuthSensitive, LimiteAuthSensitive)]
    public async Task RateLimit_MesmoCfConnectingIpAcimaDoLimite_Retorna429(string rota, int limite)
    {
        using var host = await CriarHost();

        // Conexões diferentes: o que se repete é só o IP do cliente.
        for (var i = 0; i < limite; i++)
            Assert.Equal(200, await Enviar(host, rota, IpCliente, conexao: $"10.0.1.{i + 1}"));

        Assert.Equal(429, await Enviar(host, rota, IpCliente, conexao: "10.0.1.200"));
    }

    [Theory]
    [InlineData(Login, LimiteLogin)]
    [InlineData(AuthSensitive, LimiteAuthSensitive)]
    public async Task RateLimit_ForwardedForVariandoComMesmoCfConnectingIp_NaoContornaOLimite(
        string rota,
        int limite
    )
    {
        using var host = await CriarHost();

        for (var i = 0; i < limite; i++)
            Assert.Equal(200, await Enviar(host, rota, IpCliente, $"198.51.100.{i + 1}"));

        Assert.Equal(429, await Enviar(host, rota, IpCliente, "198.51.100.200"));
    }

    // Defeito visto em produção: clientes atrás do mesmo proxy dividiam o mesmo limite.
    [Theory]
    [InlineData(Login, LimiteLogin)]
    [InlineData(AuthSensitive, LimiteAuthSensitive)]
    public async Task RateLimit_CfConnectingIpDiferenteNaMesmaConexao_TemLimiteSeparado(
        string rota,
        int limite
    )
    {
        using var host = await CriarHost();

        for (var i = 0; i < limite; i++)
            await Enviar(host, rota, IpCliente);

        Assert.Equal(429, await Enviar(host, rota, IpCliente));
        Assert.Equal(200, await Enviar(host, rota, OutroIpCliente));
    }

    [Theory]
    [InlineData(Login, LimiteLogin)]
    [InlineData(AuthSensitive, LimiteAuthSensitive)]
    public async Task RateLimit_SemCfConnectingIp_IgnoraForwardedForEUsaIpDaConexao(
        string rota,
        int limite
    )
    {
        using var host = await CriarHost();

        for (var i = 0; i < limite; i++)
            Assert.Equal(200, await Enviar(host, rota, null, $"198.51.100.{i + 1}"));

        Assert.Equal(429, await Enviar(host, rota, null, "198.51.100.200"));
        Assert.Equal(
            200,
            await Enviar(host, rota, null, "198.51.100.200", conexao: OutroIpConexao)
        );
    }

    [Theory]
    [InlineData(Login, LimiteLogin)]
    [InlineData(AuthSensitive, LimiteAuthSensitive)]
    public async Task RateLimit_CfConnectingIpIPv6_LimitaPorEndereco(string rota, int limite)
    {
        using var host = await CriarHost();

        for (var i = 0; i < limite; i++)
            Assert.Equal(200, await Enviar(host, rota, "2001:db8::1"));

        Assert.Equal(429, await Enviar(host, rota, "2001:db8::1"));
        Assert.Equal(200, await Enviar(host, rota, "2001:db8::2"));
    }
}
