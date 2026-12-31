using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PiscinaPerfeita.Api.Extension;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Extension;

// Usa AddForwardedHeadersConfig e AddRateLimitConfig reais num servidor em memória.
// Prova a nossa configuração, NÃO o comportamento do Render: que o proxy acrescenta o IP
// do cliente ao fim de X-Forwarded-For continua sendo premissa, a confirmar em produção.
// O pipeline é montado aqui; a ordem dos middlewares em Program.cs não é coberta.
//
// A janela de 1 minuto começa na primeira requisição de cada IP, não no minuto do relógio,
// e cada teste sobe o próprio host. Por isso não há virada de janela no meio do teste.
public class RateLimitConfigTests
{
    private const int LimiteLogin = 5;
    private const int LimiteAuthSensitive = 10;
    private const string IpCliente = "203.0.113.10";
    private const string OutroIpCliente = "203.0.113.20";

    private static async Task<IHost> CriarHost() =>
        await new HostBuilder()
            .UseEnvironment(Environments.Production)
            .ConfigureWebHost(web =>
                web.UseTestServer()
                    .ConfigureServices(
                        (context, services) =>
                        {
                            services.AddRouting();
                            services.AddForwardedHeadersConfig();
                            services.AddRateLimitConfig(context.HostingEnvironment);
                        }
                    )
                    .Configure(app =>
                    {
                        // Simula o proxy: todas as conexões chegam do mesmo IP.
                        app.Use(
                            (context, next) =>
                            {
                                context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");
                                return next(context);
                            }
                        );
                        app.UseForwardedHeaders();
                        app.UseRouting();
                        app.UseRateLimiter();
                        app.UseEndpoints(endpoints =>
                        {
                            endpoints
                                .MapPost("/login", () => Results.Ok())
                                .RequireRateLimiting("login");
                            endpoints
                                .MapPost("/auth-sensitive", () => Results.Ok())
                                .RequireRateLimiting("auth-sensitive");
                        });
                    })
            )
            .StartAsync();

    private static async Task<HttpStatusCode> Enviar(
        HttpClient client,
        string rota,
        string forwardedFor
    )
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, rota);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    [Theory]
    [InlineData("/login", LimiteLogin)]
    [InlineData("/auth-sensitive", LimiteAuthSensitive)]
    public async Task RateLimit_MesmoIpAcimaDoLimite_Retorna429(string rota, int limite)
    {
        using var host = await CriarHost();
        using var client = host.GetTestClient();

        for (var i = 0; i < limite; i++)
            Assert.Equal(HttpStatusCode.OK, await Enviar(client, rota, IpCliente));

        Assert.Equal(HttpStatusCode.TooManyRequests, await Enviar(client, rota, IpCliente));
    }

    // O cliente controla o início do header; só o último valor pode definir a chave.
    [Theory]
    [InlineData("/login", LimiteLogin)]
    [InlineData("/auth-sensitive", LimiteAuthSensitive)]
    public async Task RateLimit_ValorForjadoNoInicioDoHeader_NaoContornaOLimite(
        string rota,
        int limite
    )
    {
        using var host = await CriarHost();
        using var client = host.GetTestClient();

        for (var i = 0; i < limite; i++)
            Assert.Equal(
                HttpStatusCode.OK,
                await Enviar(client, rota, $"198.51.100.{i + 1}, {IpCliente}")
            );

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            await Enviar(client, rota, $"198.51.100.200, {IpCliente}")
        );
    }

    [Theory]
    [InlineData("/login", LimiteLogin)]
    [InlineData("/auth-sensitive", LimiteAuthSensitive)]
    public async Task RateLimit_UltimoIpDiferente_TemLimiteSeparado(string rota, int limite)
    {
        using var host = await CriarHost();
        using var client = host.GetTestClient();

        for (var i = 0; i < limite; i++)
            await Enviar(client, rota, IpCliente);

        Assert.Equal(HttpStatusCode.TooManyRequests, await Enviar(client, rota, IpCliente));
        Assert.Equal(HttpStatusCode.OK, await Enviar(client, rota, OutroIpCliente));
    }
}
