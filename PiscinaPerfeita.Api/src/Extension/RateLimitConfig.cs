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
            // A API roda atrás do proxy do Render, que anexa o IP do cliente ao fim de
            // X-Forwarded-For. Com ForwardLimit = 1 usamos só esse último valor (o do proxy
            // imediato): o cliente não consegue forjá-lo, porque o valor que ele mandar
            // fica antes do que o Render acrescenta. Por isso não há lista de proxies
            // confiáveis (Proxy:KnownProxies foi removida): a confiança vem do proxy do
            // Render, não de um IP configurado, que mudaria e travaria o login de todos.
            // Premissa: o Render acrescenta o IP ao header em vez de substituí-lo, e a API
            // só é alcançável pelo proxy do Render (não por conexão direta à aplicação).
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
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
            // RemoteIpAddress já resolvido pelo UseForwardedHeaders (último IP de
            // X-Forwarded-For, ver ForwardLimit acima), ou seja, o IP real do cliente
            // atrás do proxy do Render, não o IP do proxy.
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
