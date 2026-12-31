using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.AuditLogs;
using PiscinaPerfeita.Api.Service.Audit;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Audit;

// O IP auditado é o RemoteIpAddress, já resolvido por UseForwardedHeaders a partir de
// CF-Connecting-IP. X-Forwarded-For pode ser forjado pelo cliente e não é usado.
public class AuditServiceTests
{
    private static async Task<AuditLog> GravarComConexao(IPAddress? ipDaConexao)
    {
        var contexto = new DefaultHttpContext();
        contexto.Connection.RemoteIpAddress = ipDaConexao;
        contexto.Request.Headers["X-Forwarded-For"] = "198.51.100.1";

        AuditLog? gravado = null;
        var repository = new Mock<IAuditLogRepository>();
        repository
            .Setup(r => r.AddAsync(It.IsAny<AuditLog>(), It.IsAny<CancellationToken>()))
            .Callback((AuditLog log, CancellationToken _) => gravado = log)
            .Returns(Task.CompletedTask);

        var service = new AuditService(
            repository.Object,
            new Mock<IAuthenticatedUser>().Object,
            new HttpContextAccessor { HttpContext = contexto },
            NullLogger<AuditService>.Instance
        );

        await service.WriteAsync(new AuditEntry { Action = AuditActions.AuthLoginFailure });

        // WriteAsync engole exceções: sem isto, uma falha passaria despercebida.
        Assert.NotNull(gravado);
        return gravado;
    }

    [Theory]
    [InlineData("203.0.113.10")]
    [InlineData("2001:db8::1")]
    public async Task WriteAsync_ComIpDaConexao_GravaRemoteIpAddress(string ip)
    {
        var log = await GravarComConexao(IPAddress.Parse(ip));

        Assert.Equal(ip, log.IpAddress);
    }

    [Fact]
    public async Task WriteAsync_SemIpDaConexao_NaoUsaForwardedFor()
    {
        var log = await GravarComConexao(null);

        Assert.Null(log.IpAddress);
    }
}
