using Microsoft.Extensions.Configuration;
using Moq;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Service.Account;
using PiscinaPerfeita.Api.Service.Account.Google;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.Usuarios;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Account;

// A versão 1.1 exige novo aceite: quem aceitou a 1.0, ou nunca aceitou, fica pendente.
// O bloqueio da tela em si é do front.
public class NovoAceiteTermosTests
{
    private const string Email = "pessoa@example.com";
    private const string Senha = "SenhaDeTeste1";

    private readonly Mock<ITokenService> _tokens = new();

    public NovoAceiteTermosTests()
    {
        _tokens
            .Setup(t => t.GerarTokenAsync(It.IsAny<Usuario>()))
            .ReturnsAsync(new AuthTokenResult("acesso", "refresh", Guid.NewGuid(), Perfil.Operador));
    }

    public static TheoryData<string?, bool> Versoes() =>
        new()
        {
            { null, true },
            { "1.0", true },
            { "1.1", false },
        };

    private static Usuario Conta(string? versao, string? senhaHash = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Nome = "Pessoa",
            Email = Email,
            SenhaHash = senhaHash,
            TermosAceitosVersao = versao,
        };

    private AccountService CriarAccountService(IUsuarioRepository repository) =>
        new(repository, _tokens.Object, new Mock<IAuditService>().Object);

    [Theory]
    [MemberData(nameof(Versoes))]
    public async Task Login_PorVersaoAceita_InformaSePrecisaAceitar(string? versao, bool pendente)
    {
        var repository = new Mock<IUsuarioRepository>();
        repository
            .Setup(r => r.GetByEmail(Email))
            .ReturnsAsync(Conta(versao, BCrypt.Net.BCrypt.HashPassword(Senha)));

        var resultado = await CriarAccountService(repository.Object)
            .Login(new AccountRequestDto { Email = Email, Password = Senha });

        Assert.Equal(pendente, resultado.Response.User.PrecisaAceitarTermos);
    }

    [Theory]
    [MemberData(nameof(Versoes))]
    public async Task Refresh_PorVersaoAceita_InformaSePrecisaAceitar(string? versao, bool pendente)
    {
        _tokens
            .Setup(t => t.ValidarERotacionarRefreshTokenAsync("sessao"))
            .ReturnsAsync(Conta(versao));

        var resultado = await CriarAccountService(new Mock<IUsuarioRepository>().Object)
            .Refresh("sessao");

        Assert.Equal(pendente, resultado.Response.User.PrecisaAceitarTermos);
    }

    [Theory]
    [MemberData(nameof(Versoes))]
    public async Task LoginGoogle_PorVersaoAceita_InformaSePrecisaAceitar(
        string? versao,
        bool pendente
    )
    {
        var validador = new Mock<IGoogleTokenValidator>();
        validador
            .Setup(v => v.ValidarAsync("id-token"))
            .ReturnsAsync(new GoogleTokenPayload(Email, "Pessoa", true));
        var usuarios = new Mock<IUsuarioService>();
        usuarios
            .Setup(u => u.ObterOuVincularPorEmailGoogleAsync(Email))
            .ReturnsAsync(Conta(versao));

        var resultado = await new GoogleAuthService(
            validador.Object,
            usuarios.Object,
            _tokens.Object,
            new Mock<IConfiguration>().Object
        ).AutenticarAsync("id-token");

        Assert.Equal(pendente, resultado.User!.PrecisaAceitarTermos);
    }
}
