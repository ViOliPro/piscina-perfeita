using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository;
using PiscinaPerfeita.Api.Repository.Analises;
using PiscinaPerfeita.Api.Repository.AplicacoesProduto;
using PiscinaPerfeita.Api.Repository.Estoques;
using PiscinaPerfeita.Api.Repository.Locais;
using PiscinaPerfeita.Api.Repository.MovimentacoesEstoque;
using PiscinaPerfeita.Api.Repository.Piscinas;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Repository.UsuariosLocal;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.Email;
using PiscinaPerfeita.Api.Service.Usuarios;
using PiscinaPerfeita.Api.Tests.Data;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Repository;

// Repositórios reais sobre SQLite em memória. O que isso não prova está em BancoSqlite.
public sealed class ExclusaoUsuarioRepositoryTests : IDisposable
{
    private const string NomeRemovido = "Usuário removido";
    private static readonly DateTimeOffset Data = new(2026, 1, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly Guid _localAtivo = Guid.NewGuid();
    private readonly Guid _outroLocal = Guid.NewGuid();
    private readonly BancoSqlite _banco;

    public ExclusaoUsuarioRepositoryTests()
    {
        _banco = new BancoSqlite(_localAtivo);
        Gravar(
            new Local { Id = _localAtivo, Nome = "Local ativo" },
            new Local { Id = _outroLocal, Nome = "Outro local" }
        );
    }

    public void Dispose() => _banco.Dispose();

    private void Gravar(params object[] entidades)
    {
        using var contexto = _banco.NovoContexto();
        contexto.AddRange(entidades);
        contexto.SaveChanges();
    }

    // Com ExcluidoEm preenchido e os dados intactos: assim o que se testa é o filtro, e não
    // o e-mail nulo deixado pela anonimização.
    private Usuario GravarUsuario(string email, bool desativado = false)
    {
        var usuario = new Usuario
        {
            Id = Guid.NewGuid(),
            Nome = "Fulano de Teste",
            Email = email,
            Cpf = "00000000191",
            SenhaHash = "hash-de-teste",
            LoginGoogle = true,
            Role = Role.Usuario,
            SecurityStamp = "stamp-original",
            LocalId = _localAtivo,
            ExcluidoEm = desativado ? Data : null,
        };
        Gravar(usuario);
        return usuario;
    }

    private Guid GravarVinculo(Guid usuarioId, Guid localId)
    {
        var vinculo = new UsuarioLocal
        {
            Id = Guid.NewGuid(),
            UsuarioId = usuarioId,
            LocalId = localId,
        };
        Gravar(vinculo);
        return vinculo.Id;
    }

    private Guid GravarConvite(string email, Guid? criadoPor = null, DateTime? usadoEm = null)
    {
        var convite = new ConviteToken
        {
            Id = Guid.NewGuid(),
            Email = email,
            CriadoPorId = criadoPor ?? Guid.NewGuid(),
            TokenHash = Guid.NewGuid().ToString(),
            ExpiraEm = Data.UtcDateTime,
            UsadoEm = usadoEm,
        };
        Gravar(convite);
        return convite.Id;
    }

    private async Task Executar(Func<UsuarioRepository, Task> operacao)
    {
        await using var contexto = _banco.NovoContexto();
        await operacao(new UsuarioRepository(contexto));
    }

    private async Task<Usuario> LerUsuario(Guid id)
    {
        await using var contexto = _banco.NovoContexto();
        return await contexto.Usuarios.AsNoTracking().SingleAsync(u => u.Id == id);
    }

    [Fact]
    public async Task Anonimizar_ContaAtiva_ApagaDadosPessoaisERotacionaStampSoDoAlvo()
    {
        var alvo = GravarUsuario("alvo@example.com");
        var outro = GravarUsuario("outro@example.com");

        await Executar(r => r.Anonimizar(alvo.Id));

        var depois = await LerUsuario(alvo.Id);
        Assert.Equal(NomeRemovido, depois.Nome);
        Assert.Null(depois.Email);
        Assert.Null(depois.Cpf);
        Assert.Null(depois.SenhaHash);
        Assert.False(depois.LoginGoogle);
        Assert.NotEqual("stamp-original", depois.SecurityStamp);
        Assert.NotNull(depois.ExcluidoEm);

        var intacto = await LerUsuario(outro.Id);
        Assert.Equal("outro@example.com", intacto.Email);
        Assert.Equal("stamp-original", intacto.SecurityStamp);
        Assert.Null(intacto.ExcluidoEm);
    }

    [Fact]
    public async Task Anonimizar_ContaJaDesativada_LancaKeyNotFoundException()
    {
        var desativado = GravarUsuario("desativado@example.com", desativado: true);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => Executar(r => r.Anonimizar(desativado.Id))
        );
    }

    // Cada busca é conferida também com uma conta ativa, para não passar por nunca achar nada.
    private static readonly Dictionary<
        string,
        Func<UsuarioRepository, Usuario, Guid, Task<bool>>
    > Buscas = new()
    {
        ["GetById"] = async (r, u, _) => await r.GetById(u.Id) != null,
        ["GetByIdDto"] = async (r, u, _) => await r.GetByIdDto(u.Id) != null,
        ["GetByEmail"] = async (r, u, _) => await r.GetByEmail(u.Email!) != null,
        ["GetNameById"] = async (r, u, _) => await r.GetNameById(u.Id) != null,
        ["GetPasswordById"] = async (r, u, _) => await r.GetPasswordById(u.Id) != null,
        ["Show"] = async (r, u, _) => (await r.Show()).Any(x => x.Id == u.Id),
        ["FilterRoleUsuario"] = async (r, u, local) =>
            (await r.FilterRoleUsuario(local)).Any(x => x.Id == u.Id),
        ["GetPasswordResetToken"] = async (r, u, _) =>
            await r.GetPasswordResetToken($"token-{u.Id}") != null,
    };

    public static TheoryData<string> NomesDasBuscas() => new(Buscas.Keys);

    [Theory]
    [MemberData(nameof(NomesDasBuscas))]
    public async Task Busca_ContaDesativada_NaoEncontra(string busca)
    {
        var ativo = GravarUsuario("ativo@example.com");
        var desativado = GravarUsuario("desativado@example.com", desativado: true);
        foreach (var usuario in new[] { ativo, desativado })
        {
            GravarVinculo(usuario.Id, _localAtivo);
            Gravar(
                new PasswordResetToken
                {
                    Id = Guid.NewGuid(),
                    UsuarioId = usuario.Id,
                    TokenHash = $"token-{usuario.Id}",
                    ExpiraEm = Data.UtcDateTime,
                }
            );
        }

        await using var contexto = _banco.NovoContexto();
        var repository = new UsuarioRepository(contexto);

        Assert.True(await Buscas[busca](repository, ativo, _localAtivo));
        Assert.False(await Buscas[busca](repository, desativado, _localAtivo));
    }

    private static readonly Dictionary<string, Func<UsuarioRepository, Guid, Task>> Escritas = new()
    {
        ["Update"] = (r, id) => r.Update(id, new Usuario { Nome = "Novo nome" }),
        ["UpdateUltimoLocal"] = (r, id) => r.UpdateUltimoLocal(id, Guid.NewGuid()),
        ["AceitarTermos"] = (r, id) => r.AceitarTermos(id, "1.1"),
        ["RotateSecurityStamp"] = (r, id) => r.RotateSecurityStamp(id),
        ["MarcarLoginGoogle"] = (r, id) => r.MarcarLoginGoogle(id),
    };

    public static TheoryData<string> NomesDasEscritas() => new(Escritas.Keys);

    [Theory]
    [MemberData(nameof(NomesDasEscritas))]
    public async Task Escrita_ContaDesativada_LancaKeyNotFoundException(string escrita)
    {
        var desativado = GravarUsuario("desativado@example.com", desativado: true);

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () => Executar(r => Escritas[escrita](r, desativado.Id))
        );
    }

    [Fact]
    public async Task EstaExcluido_AtivoDesativadoEInexistente_SoDesativadoRetornaTrue()
    {
        var ativo = GravarUsuario("ativo@example.com");
        var desativado = GravarUsuario("desativado@example.com", desativado: true);

        await Executar(async r =>
        {
            Assert.True(await r.EstaExcluido(desativado.Id));
            Assert.False(await r.EstaExcluido(ativo.Id));
            Assert.False(await r.EstaExcluido(Guid.NewGuid()));
        });
    }

    [Fact]
    public async Task ApagarConvitesRecebidos_MaiusculasDiferentes_ApagaPendentesEUsadosSoDoAlvo()
    {
        var alvo = GravarUsuario("Alvo@Example.com");
        GravarConvite("alvo@example.com");
        GravarConvite("ALVO@EXAMPLE.COM", usadoEm: Data.UtcDateTime);
        var deOutro = GravarConvite("outro@example.com");

        await Executar(r => r.ApagarConvitesRecebidos(alvo.Id));

        await using var contexto = _banco.NovoContexto();
        Assert.Equal(deOutro, (await contexto.ConviteTokens.SingleAsync()).Id);
    }

    [Fact]
    public async Task InvalidarConvitesEmitidos_PendentesEUsados_InvalidaSoPendentesDoAlvo()
    {
        var alvo = GravarUsuario("alvo@example.com");
        var pendente = GravarConvite("a@example.com", alvo.Id);
        var usado = GravarConvite("b@example.com", alvo.Id, Data.UtcDateTime);
        var deOutro = GravarConvite("c@example.com");

        await Executar(r => r.InvalidarConvitesEmitidos(alvo.Id));

        await using var contexto = _banco.NovoContexto();
        var usadoEm = await contexto.ConviteTokens.ToDictionaryAsync(c => c.Id, c => c.UsadoEm);
        Assert.NotNull(usadoEm[pendente]);
        Assert.Equal(Data.UtcDateTime, usadoEm[usado]);
        Assert.Null(usadoEm[deOutro]);
    }

    [Fact]
    public async Task DeleteByUsuarioELocal_VinculosEmDoisLocais_ApagaSoOsDoLocalInformado()
    {
        var alvo = GravarUsuario("alvo@example.com");
        var colega = GravarUsuario("colega@example.com");
        GravarVinculo(alvo.Id, _localAtivo);
        GravarVinculo(alvo.Id, _localAtivo); // duplicado: sai junto
        var noOutroLocal = GravarVinculo(alvo.Id, _outroLocal);
        var doColega = GravarVinculo(colega.Id, _localAtivo);

        await using var contexto = _banco.NovoContexto();
        await new UsuarioLocalRepository(contexto).DeleteByUsuarioELocal(alvo.Id, _localAtivo);

        var restantes = await contexto.UsuariosLocal.Select(v => v.Id).ToListAsync();
        Assert.Equal(new[] { noOutroLocal, doColega }.Order(), restantes.Order());
    }

    [Fact]
    public async Task Historico_AposAnonimizar_ContinuaVisivelComNomeGenerico()
    {
        var alvo = GravarUsuario("alvo@example.com");
        var produto = new Produto { Id = Guid.NewGuid(), LocalId = _localAtivo, Nome = "Cloro", UnidadeMedida = "kg" };
        var deposito = new Deposito { Id = Guid.NewGuid(), LocalId = _localAtivo, Nome = "Depósito" };
        var piscina = new Piscina { Id = Guid.NewGuid(), LocalId = _localAtivo, UsuarioId = alvo.Id, Nome = "Piscina" };
        var analise = new Analise { Id = Guid.NewGuid(), LocalId = _localAtivo, UsuarioId = alvo.Id, PiscinaId = piscina.Id, DataAnalise = Data };
        var estoque = new Estoque { Id = Guid.NewGuid(), LocalId = _localAtivo, UsuarioId = alvo.Id, ProdutoId = produto.Id, DepositoId = deposito.Id };
        var movimentacao = new MovimentacaoEstoque { Id = Guid.NewGuid(), LocalId = _localAtivo, UsuarioId = alvo.Id, ProdutoId = produto.Id, DepositoId = deposito.Id, PiscinaId = piscina.Id, Quantidade = 1m, DataMovimentacao = Data };
        var aplicacao = new AplicacaoProduto { Id = Guid.NewGuid(), LocalId = _localAtivo, UsuarioId = alvo.Id, ProdutoId = produto.Id, DepositoId = deposito.Id, PiscinaId = piscina.Id, Quantidade = 1m, UnidadeLancamento = "kg", DataAplicacao = Data };
        Gravar(produto, deposito, piscina, analise, estoque, movimentacao, aplicacao);

        await Executar(r => r.Anonimizar(alvo.Id));

        await using var contexto = _banco.NovoContexto();
        var esperado = new NomeIdDto(alvo.Id, NomeRemovido);
        Assert.Equal(esperado, (await new PiscinaRepository(contexto).GetById(piscina.Id))?.UsuarioPiscina);
        Assert.Equal(esperado, (await new AnaliseRepository(contexto).GetById(analise.Id))?.Usuario);
        Assert.Equal(esperado, (await new EstoqueRepository(contexto).GetById(estoque.Id))?.Usuario);
        Assert.Equal(esperado, (await new MovimentacaoRepository(contexto).GetById(movimentacao.Id))?.Usuario);
        Assert.Equal(esperado, (await new AplicacaoProdutoRepository(contexto).GetById(aplicacao.Id))?.Usuario);
    }

    // Service, repositórios e UnitOfWork reais juntos.

    private UsuarioService CriarService(
        PiscinaPerfeitaContext contexto,
        IRefreshTokenRepository refreshTokens
    )
    {
        _banco.User.Setup(u => u.IsSuperAdmin()).Returns(true);
        _banco.User.Setup(u => u.GetUserId()).Returns(Guid.NewGuid());

        return new UsuarioService(
            new UsuarioRepository(contexto),
            _banco.User.Object,
            new UsuarioLocalRepository(contexto),
            new Mock<ILocalRepository>().Object,
            new Mock<IConfiguration>().Object,
            new Mock<IEmailService>().Object,
            new UnitOfWork(contexto),
            refreshTokens,
            new Mock<IAuditService>().Object
        );
    }

    private Usuario GravarContaCompleta()
    {
        var alvo = GravarUsuario("alvo@example.com");
        GravarVinculo(alvo.Id, _localAtivo);
        GravarVinculo(alvo.Id, _outroLocal);
        GravarConvite("alvo@example.com");
        Gravar(
            new RefreshToken { Id = Guid.NewGuid(), UsuarioId = alvo.Id, TokenHash = "sessao", ExpiraEm = Data.UtcDateTime },
            new PasswordResetToken { Id = Guid.NewGuid(), UsuarioId = alvo.Id, TokenHash = "link", ExpiraEm = Data.UtcDateTime }
        );
        return alvo;
    }

    [Fact]
    public async Task DesativarConta_ComRepositoriosReais_NaoDeixaAcessoRestante()
    {
        var alvo = GravarContaCompleta();
        await using (var contexto = _banco.NovoContexto())
            await CriarService(contexto, new RefreshTokenRepository(contexto)).Delete(alvo.Id);

        await using var leitura = _banco.NovoContexto();
        Assert.NotNull((await LerUsuario(alvo.Id)).ExcluidoEm);
        Assert.Empty(await leitura.UsuariosLocal.ToListAsync());
        Assert.Empty(await leitura.ConviteTokens.ToListAsync());
        Assert.NotNull((await leitura.RefreshTokens.SingleAsync()).RevogadoEm);
        Assert.NotNull((await leitura.PasswordResetTokens.SingleAsync()).UsadoEm);
    }

    [Fact]
    public async Task DesativarConta_FalhaNoMeio_DesfazTudo()
    {
        var alvo = GravarContaCompleta();
        var refreshTokens = new Mock<IRefreshTokenRepository>();
        refreshTokens
            .Setup(r => r.RevokeAllByUsuario(alvo.Id))
            .ThrowsAsync(new TimeoutException("falha simulada"));

        await using (var contexto = _banco.NovoContexto())
            await Assert.ThrowsAsync<TimeoutException>(
                () => CriarService(contexto, refreshTokens.Object).Delete(alvo.Id)
            );

        await using var leitura = _banco.NovoContexto();
        var depois = await LerUsuario(alvo.Id);
        Assert.Null(depois.ExcluidoEm);
        Assert.Equal("alvo@example.com", depois.Email);
        Assert.Equal(2, await leitura.UsuariosLocal.CountAsync());
        Assert.Equal(1, await leitura.ConviteTokens.CountAsync());
    }
}
