using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using PiscinaPerfeita.Api.Controllers;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Helpers.Security;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository;
using PiscinaPerfeita.Api.Repository.Locais;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Repository.UsuariosLocal;
using PiscinaPerfeita.Api.Service.Account;
using PiscinaPerfeita.Api.Service.Account.Google;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.Email;
using PiscinaPerfeita.Api.Service.Usuarios;
using PiscinaPerfeita.Api.Tests.Data;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Account;

// Conta de demonstração: a senha é pública, então ela só entra com e-mail e senha e não
// pode ser tomada por redefinição de senha nem pelo Google. Services e repositórios reais
// sobre SQLite em memória; só o envio de e-mail e a validação do token do Google são dublês.
public sealed class ContaDemonstracaoAcessoTests : IDisposable
{
    private const string EmailDemonstracao = "demo@example.com";
    private const string OutroEmail = "outra@example.com";
    private const string Senha = "SenhaDeTeste1";
    private const string SenhaNova = "SenhaNova123";
    private const string Stamp = "stamp-original";
    private const string TokenReset = "token-de-redefinicao";
    private const string IdToken = "id-token";

    // Datas fixas e distantes: o resultado não depende do dia em que o teste roda.
    private static readonly DateTime Validade = new(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly string SenhaHash = BCrypt.Net.BCrypt.HashPassword(Senha, 4);

    private readonly Guid _local = Guid.NewGuid();
    private readonly BancoSqlite _banco;
    private readonly PiscinaPerfeitaContext _contexto;
    private readonly Mock<IEmailService> _email = new();
    private readonly Mock<IGoogleTokenValidator> _validador = new();
    private readonly UsuarioService _usuarios;
    private readonly GoogleAuthService _google;
    private readonly AccountService _account;
    private readonly AccountController _controller;

    public ContaDemonstracaoAcessoTests()
    {
        _banco = new BancoSqlite(_local);
        _contexto = _banco.NovoContexto();
        Gravar(new Local { Id = _local, Nome = "Local" });

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(
                new Dictionary<string, string?>
                {
                    ["ContaDemonstracao:Email"] = EmailDemonstracao,
                    ["Frontend:BaseUrl"] = "https://front.example.com",
                    ["Jwt:Key"] = "chave-usada-somente-nos-testes-automatizados",
                }
            )
            .Build();
        var usuarioRepository = new UsuarioRepository(_contexto);
        var vinculoRepository = new UsuarioLocalRepository(_contexto);
        var localRepository = new LocalRepository(_contexto);
        var refreshTokens = new RefreshTokenRepository(_contexto);
        var unitOfWork = new UnitOfWork(_contexto);
        var audit = new Mock<IAuditService>().Object;

        _usuarios = new UsuarioService(
            usuarioRepository,
            _banco.User.Object,
            vinculoRepository,
            localRepository,
            config,
            _email.Object,
            unitOfWork,
            refreshTokens,
            audit
        );
        var tokens = new TokenService(
            usuarioRepository,
            vinculoRepository,
            localRepository,
            refreshTokens,
            config,
            unitOfWork
        );
        _google = new GoogleAuthService(_validador.Object, _usuarios, tokens, config);
        _account = new AccountService(usuarioRepository, tokens, audit);
        _controller = new AccountController(_account, _banco.User.Object, _usuarios, _google);
    }

    public void Dispose()
    {
        _contexto.Dispose();
        _banco.Dispose();
    }

    private void Gravar(params object[] entidades)
    {
        using var contexto = _banco.NovoContexto();
        contexto.AddRange(entidades);
        contexto.SaveChanges();
    }

    private Guid GravarConta(string email)
    {
        var id = Guid.NewGuid();
        Gravar(
            new Usuario
            {
                Id = id,
                Nome = "Pessoa de Teste",
                Email = email,
                SenhaHash = SenhaHash,
                SecurityStamp = Stamp,
            },
            new UsuarioLocal
            {
                Id = Guid.NewGuid(),
                UsuarioId = id,
                LocalId = _local,
                Perfil = Perfil.Visualizador,
            }
        );
        return id;
    }

    private void GravarTokenReset(Guid usuarioId) =>
        Gravar(
            new PasswordResetToken
            {
                Id = Guid.NewGuid(),
                UsuarioId = usuarioId,
                TokenHash = TokenHasher.Hash(TokenReset),
                ExpiraEm = Validade,
            }
        );

    private void GravarConvite(string email) =>
        Gravar(
            new ConviteToken
            {
                Id = Guid.NewGuid(),
                Email = email,
                LocalId = _local,
                Perfil = Perfil.Visualizador,
                CriadoPorId = Guid.NewGuid(),
                TokenHash = $"convite-{email}",
                ExpiraEm = Validade,
            }
        );

    private void TokenGoogleDe(string email) =>
        _validador
            .Setup(v => v.ValidarAsync(IdToken))
            .ReturnsAsync(new GoogleTokenPayload(email, "Pessoa de Teste", true));

    // Tudo o que as rotas de acesso poderiam alterar, para comparar antes e depois.
    private async Task<string> Retrato()
    {
        await using var contexto = _banco.NovoContexto();
        return JsonSerializer.Serialize(
            new
            {
                usuarios = await contexto
                    .Usuarios.OrderBy(u => u.Id)
                    .Select(u => new
                    {
                        u.Id,
                        u.Email,
                        u.SenhaHash,
                        u.LoginGoogle,
                        u.SecurityStamp,
                        u.UltimoLocalId,
                    })
                    .ToListAsync(),
                resets = await contexto
                    .PasswordResetTokens.OrderBy(t => t.Id)
                    .Select(t => new { t.Id, t.UsadoEm })
                    .ToListAsync(),
                convites = await contexto
                    .ConviteTokens.OrderBy(c => c.Id)
                    .Select(c => new { c.Id, c.UsadoEm })
                    .ToListAsync(),
                sessoes = await contexto.RefreshTokens.CountAsync(),
            }
        );
    }

    private async Task<Usuario> LerConta(Guid id)
    {
        await using var contexto = _banco.NovoContexto();
        return await contexto.Usuarios.SingleAsync(u => u.Id == id);
    }

    private void VerificarEnvios(string destinatario, Times vezes) =>
        _email.Verify(
            e =>
                e.EnviarRedefinicaoSenhaAsync(
                    destinatario,
                    It.IsAny<string>(),
                    It.IsAny<string>()
                ),
            vezes
        );

    // Esqueci minha senha

    [Theory]
    [InlineData(EmailDemonstracao)]
    [InlineData("Demo@Example.com")]
    public async Task EsqueciSenha_ContaDemonstracao_NaoCriaTokenNemEnviaEmail(string gravado)
    {
        GravarConta(gravado);
        var antes = await Retrato();

        await _usuarios.EsqueciSenha(new EsqueciSenhaRequestDto { Email = gravado });

        Assert.Equal(antes, await Retrato());
        _email.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EsqueciSenha_OutraConta_CriaTokenEEnviaEmail()
    {
        var id = GravarConta(OutroEmail);

        await _usuarios.EsqueciSenha(new EsqueciSenhaRequestDto { Email = OutroEmail });

        await using var contexto = _banco.NovoContexto();
        Assert.Equal(id, (await contexto.PasswordResetTokens.SingleAsync()).UsuarioId);
        VerificarEnvios(OutroEmail, Times.Once());
    }

    [Fact]
    public async Task EsqueciSenha_EmailInexistente_SaiEmSilencio()
    {
        var antes = await Retrato();

        await _usuarios.EsqueciSenha(new EsqueciSenhaRequestDto { Email = OutroEmail });

        Assert.Equal(antes, await Retrato());
        _email.VerifyNoOtherCalls();
    }

    // Resposta diferente revelaria quais contas existem ou são protegidas.
    [Fact]
    public async Task EsqueciSenhaNoController_DemonstracaoOutraEInexistente_RespondeIgual()
    {
        GravarConta(EmailDemonstracao);
        GravarConta(OutroEmail);

        var respostas = new List<string>();
        foreach (var email in new[] { EmailDemonstracao, OutroEmail, "ninguem@example.com" })
        {
            var resultado = Assert.IsType<OkObjectResult>(
                await _controller.EsqueciSenha(new EsqueciSenhaRequestDto { Email = email })
            );
            respostas.Add($"{resultado.StatusCode} {JsonSerializer.Serialize(resultado.Value)}");
        }

        Assert.Single(respostas.Distinct());
        VerificarEnvios(OutroEmail, Times.Once()); // a outra conta seguiu mesmo o caminho real
    }

    // Redefinir a senha com um token já emitido

    [Fact]
    public async Task UpdatePasswordResetToken_ContaDemonstracao_RecusaComoTokenInvalidoSemAlterar()
    {
        GravarTokenReset(GravarConta(EmailDemonstracao));
        var antes = await Retrato();

        var recusa = await Assert.ThrowsAsync<InvalidOperationException>(
            () =>
                _usuarios.UpdatePasswordResetToken(
                    new RedefinirSenhaRequestDto { Token = TokenReset, NovaSenha = SenhaNova }
                )
        );
        var tokenInvalido = await Assert.ThrowsAsync<InvalidOperationException>(
            () =>
                _usuarios.UpdatePasswordResetToken(
                    new RedefinirSenhaRequestDto { Token = "nao-existe", NovaSenha = SenhaNova }
                )
        );

        Assert.Equal(tokenInvalido.Message, recusa.Message);
        Assert.Equal(antes, await Retrato());
    }

    [Fact]
    public async Task UpdatePasswordResetToken_OutraConta_TrocaASenhaEMarcaOToken()
    {
        var id = GravarConta(OutroEmail);
        GravarTokenReset(id);

        await _usuarios.UpdatePasswordResetToken(
            new RedefinirSenhaRequestDto { Token = TokenReset, NovaSenha = SenhaNova }
        );

        var conta = await LerConta(id);
        Assert.True(BCrypt.Net.BCrypt.Verify(SenhaNova, conta.SenhaHash));
        Assert.NotEqual(Stamp, conta.SecurityStamp);
        await using var contexto = _banco.NovoContexto();
        Assert.NotNull((await contexto.PasswordResetTokens.SingleAsync()).UsadoEm);
    }

    // Google

    private Task<AuthResult> EntrarComGoogle(bool completandoConvite) =>
        completandoConvite
            ? _google.CompletarCadastroAsync(IdToken, aceiteTermos: true)
            : _google.AutenticarAsync(IdToken);

    // O convite pendente cobre também a criação da conta quando ela ainda não existe.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public async Task Google_ContaDemonstracao_RecusaSemAlterarNemCriarSessao(
        bool completandoConvite,
        bool contaExiste
    )
    {
        if (contaExiste)
            GravarConta(EmailDemonstracao);
        GravarConvite(EmailDemonstracao);
        TokenGoogleDe(EmailDemonstracao);
        var antes = await Retrato();

        var resultado = await EntrarComGoogle(completandoConvite);

        Assert.False(resultado.Sucesso);
        Assert.Equal(AuthErro.AcessoNaoLiberado, resultado.Erro);
        Assert.Contains("demonstração", resultado.Mensagem);
        Assert.Null(resultado.Token);
        Assert.Null(resultado.RefreshToken);
        Assert.Equal(antes, await Retrato());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Google_OutraConta_EntraECriaSessao(bool completandoConvite)
    {
        var id = GravarConta(OutroEmail);
        TokenGoogleDe(OutroEmail);

        var resultado = await EntrarComGoogle(completandoConvite);

        Assert.True(resultado.Sucesso);
        Assert.NotEmpty(resultado.Token!);
        Assert.True((await LerConta(id)).LoginGoogle);
        await using var contexto = _banco.NovoContexto();
        Assert.Equal(id, (await contexto.RefreshTokens.SingleAsync()).UsuarioId);
    }

    [Fact]
    public async Task CompletarCadastroAsync_OutroEmailComConvite_CriaContaEEntra()
    {
        GravarConvite(OutroEmail);
        TokenGoogleDe(OutroEmail);

        var resultado = await EntrarComGoogle(completandoConvite: true);

        Assert.True(resultado.Sucesso);
        await using var contexto = _banco.NovoContexto();
        Assert.Equal(OutroEmail, (await contexto.Usuarios.SingleAsync()).Email);
    }

    // O que continua permitido

    [Fact]
    public async Task Login_ContaDemonstracaoComEmailESenha_Entra()
    {
        var id = GravarConta(EmailDemonstracao);

        var resultado = await _account.Login(
            new AccountRequestDto { Email = EmailDemonstracao, Password = Senha }
        );

        Assert.NotEmpty(resultado.Response.AccessToken);
        Assert.Equal(id, resultado.Response.User.UserId);
        await using var contexto = _banco.NovoContexto();
        Assert.Equal(id, (await contexto.RefreshTokens.SingleAsync()).UsuarioId);
    }

    [Fact]
    public async Task Update_SuperAdminNaContaDemonstracao_TrocaEmailESenha()
    {
        var id = GravarConta(EmailDemonstracao);
        var superAdmin = Guid.NewGuid();
        _banco.User.Setup(u => u.IsSuperAdmin()).Returns(true);
        _banco.User.Setup(u => u.GetUserId()).Returns(superAdmin);
        _banco
            .User.Setup(u => u.GetCurrentUser())
            .ReturnsAsync(new CurrentUser { UserId = superAdmin, Role = Role.SuperAdmin });

        await _usuarios.Update(
            id,
            new UsuarioRequestUpdateDto { Email = "nova-demo@example.com", SenhaHash = SenhaNova }
        );

        var conta = await LerConta(id);
        Assert.Equal("nova-demo@example.com", conta.Email);
        Assert.True(BCrypt.Net.BCrypt.Verify(SenhaNova, conta.SenhaHash));
    }
}
