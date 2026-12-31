using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

namespace PiscinaPerfeita.Api.Extension
{
    // Fora de Program.cs para os testes usarem a configuração real num servidor
    // em memória, sem banco. O pipeline precisa chamar UseForwardedHeaders()
    // antes de UseRateLimiter().
    public static class RateLimitConfig
    {
        public static IServiceCollection AddForwardedHeadersConfig(this IServiceCollection services)
        {
            // No Render, o tráfego público passa pelo Cloudflare e depois pelo load
            // balancer do Render. O IP do cliente vem de CF-Connecting-IP, não de
            // X-Forwarded-For: em produção o último valor de X-Forwarded-For era um IP
            // interno do Render (10.x), e o primeiro pode ser forjado pelo cliente.
            // CF-Connecting-IP é confiável porque quem o escreve é o Cloudflare, que
            // rejeita (403) a requisição pública que já traga esse header.
            // Exceção: a rede privada do Render não passa pelo Cloudflare, então outro
            // serviço da mesma rede poderia enviar qualquer valor. No docker-compose não
            // há Cloudflare: é o Caddy que sobrescreve o header (ver Caddyfile).
            // Sem o header, vale o IP da conexão.
            // Não há lista de proxies confiáveis porque o IP do proxy do Render muda, e
            // fixá-lo travaria o login de todos.
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.ForwardedForHeaderName = "CF-Connecting-IP";
                options.ForwardLimit = 1;
                // Vazias de forma explícita: removem os padrões (loopback) e nenhum peer
                // fica listado como proxy confiável. Ver comentário acima.
                options.KnownIPNetworks.Clear();
                options.KnownProxies.Clear();
            });

            return services;
        }

        public static IServiceCollection AddRateLimitConfig(
            this IServiceCollection services,
            IHostEnvironment environment
        )
        {
            // Rate limiting de login e endpoints anônimos sensíveis. A chave é o
            // RemoteIpAddress já resolvido pelo UseForwardedHeaders (CF-Connecting-IP,
            // ver acima), ou seja, o IP real do cliente, não o IP do proxy.
            // Em Development o limite é bem mais alto pra não travar os testes manuais.

            var loginPermitLimit = environment.IsDevelopment() ? 1000 : 5;
            var authSensitivePermitLimit = environment.IsDevelopment() ? 1000 : 10;

            services.AddRateLimiter(options =>
            {
                options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

                // Partitionado por IP — cada IP tem sua própria janela, então um
                // atacante só se limita a si mesmo, não trava o login de todo mundo.
                options.AddPolicy(
                    "login",
                    context =>
                        RateLimitPartition.GetFixedWindowLimiter(
                            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                            factory: _ => new FixedWindowRateLimiterOptions
                            {
                                Window = TimeSpan.FromMinutes(1),
                                PermitLimit = loginPermitLimit,
                                QueueLimit = 0,
                            }
                        )
                );

                // Endpoints sensíveis e anônimos que não passam por "login": protege
                // esqueci-senha (email bombing / gasto de cota do Resend),
                // redefinir-senha e completar-convite (brute-force de token) contra
                // abuso não autenticado. Também por IP.
                options.AddPolicy(
                    "auth-sensitive",
                    context =>
                        RateLimitPartition.GetFixedWindowLimiter(
                            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                            factory: _ => new FixedWindowRateLimiterOptions
                            {
                                Window = TimeSpan.FromMinutes(1),
                                PermitLimit = authSensitivePermitLimit,
                                QueueLimit = 0,
                            }
                        )
                );
            });

            return services;
        }
    }
}
