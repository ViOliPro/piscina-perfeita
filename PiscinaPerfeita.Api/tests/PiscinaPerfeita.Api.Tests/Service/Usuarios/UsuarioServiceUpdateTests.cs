using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers;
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

namespace PiscinaPerfeita.Api.Tests.Service.Usuarios;

// Service e repositórios reais sobre SQLite em memória: o que importa aqui é o que fica
// gravado. Os limites do SQLite estão descritos em BancoSqlite.
public sealed class UsuarioServiceUpdateTests : IDisposable
{
    private const string Email = "alvo@example.com";
    private const string OutroEmail = "novo@example.com";
    private const string HashAtual = "hash-atual";
    private const string Stamp = "stamp-original";
    private const string Cpf = "00000000191";
    private const string SenhaNova = "SenhaNova123";

    private readonly Guid _localAtivo = Guid.NewGuid();
    private readonly Guid _outroLocal = Guid.NewGuid();
    private readonly BancoSqlite _banco;
    private readonly PiscinaPerfeitaContext _contexto;
    private readonly UsuarioService _service;

    public UsuarioServiceUpdateTests()
    {
        _banco = new BancoSqlite(_localAtivo);
        Gravar(
            new Local { Id = _localAtivo, Nome = "Local ativo" },
            new Local { Id = _outroLocal, Nome = "Outro local" }
        );

        _contexto = _banco.NovoContexto();
        _service = new UsuarioService(
            new UsuarioRepository(_contexto),
            _banco.User.Object,
            new UsuarioLocalRepository(_contexto),
            new LocalRepository(_contexto),
            new Mock<IConfiguration>().Object,
            new Mock<IEmailService>().Object,
            new UnitOfWork(_contexto),
            new RefreshTokenRepository(_contexto),
            new Mock<IAuditService>().Object
        );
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

    private Guid GravarUsuario(
        Guid localId,
        string? senhaHash = HashAtual,
        Role role = Role.Usuario
    )
    {
        var id = Guid.NewGuid();
        Gravar(
            new Usuario
            {
                Id = id,
                Nome = "Nome atual",
                Email = Email,
                Cpf = Cpf,
                SenhaHash = senhaHash,
                Role = role,
                SecurityStamp = Stamp,
                TermosAceitosVersao = "1.0",
            },
            new UsuarioLocal
            {
                Id = Guid.NewGuid(),
                UsuarioId = id,
                LocalId = localId,
                Perfil = Perfil.Operador,
            }
        );
        return id;
    }

    private void Logar(Guid userId, Role role = Role.Usuario)
    {
        var superAdmin = role == Role.SuperAdmin;
        _banco.User.Setup(u => u.GetUserId()).Returns(userId);
        _banco.User.Setup(u => u.IsSuperAdmin()).Returns(superAdmin);
        _banco
            .User.Setup(u => u.GetCurrentUser())
            .ReturnsAsync(
                new CurrentUser
                {
                    UserId = userId,
                    LocalId = _localAtivo,
                    Role = role,
                    Perfil = Perfil.Administrador,
                }
            );
    }

    private Usuario Ler(Guid id)
    {
        using var contexto = _banco.NovoContexto();
        return contexto.Usuarios.AsNoTracking().Single(u => u.Id == id);
    }

    private void VerificarNadaMudou(Guid id, Role role = Role.Usuario)
    {
        var usuario = Ler(id);
        Assert.Equal("Nome atual", usuario.Nome);
        Assert.Equal(Email, usuario.Email);
        Assert.Equal(HashAtual, usuario.SenhaHash);
        Assert.Equal(Stamp, usuario.SecurityStamp);
        Assert.Equal(role, usuario.Role);
    }

    // Meu perfil

    [Fact]
    public async Task UpdateMyProfileAsync_SoNome_PreservaSenhaCpfEStamp()
    {
        var id = GravarUsuario(_localAtivo);
        Logar(id);

        var resposta = await _service.UpdateMyProfileAsync(
            new UsuarioRequestUpdateDto { Nome = "Nome novo", Email = Email }
        );

        Assert.Equal("Nome novo", resposta.Nome);
        Assert.Equal(Email, resposta.Email);
        var gravado = Ler(id);
        Assert.Equal("Nome novo", gravado.Nome);
        Assert.Equal(HashAtual, gravado.SenhaHash);
        Assert.Equal(Cpf, gravado.Cpf);
        Assert.Equal(Stamp, gravado.SecurityStamp);
    }

    [Fact]
    public async Task UpdateMyProfileAsync_TrocaEmail_GravaERotacionaSecurityStampSemPerderSenha()
    {
        var id = GravarUsuario(_localAtivo);
        Logar(id);

        var resposta = await _service.UpdateMyProfileAsync(
            new UsuarioRequestUpdateDto { Nome = "Nome novo", Email = OutroEmail }
        );

        Assert.Equal("Nome novo", resposta.Nome);
        Assert.Equal(OutroEmail, resposta.Email);
        var gravado = Ler(id);
        Assert.Equal(OutroEmail, gravado.Email);
        Assert.Equal(HashAtual, gravado.SenhaHash);
        Assert.Equal(Cpf, gravado.Cpf);
        Assert.NotEqual(Stamp, gravado.SecurityStamp);
    }

    [Fact]
    public async Task UpdateMyProfileAsync_ContaSoGoogle_ContinuaSemSenha()
    {
        var id = GravarUsuario(_localAtivo, senhaHash: null);
        Logar(id);

        await _service.UpdateMyProfileAsync(new UsuarioRequestUpdateDto { Nome = "Nome novo" });

        var gravado = Ler(id);
        Assert.Equal("Nome novo", gravado.Nome);
        Assert.Null(gravado.SenhaHash);
    }

    // Administrador sobre outra pessoa: a conta vale para todos os Locais, então ele não
    // pode trocar o que permitiria entrar como ela.

    [Fact]
    public async Task Update_AdministradorTrocaSenhaDeOutraPessoa_LancaPermissaoNegadaExceptionSemGravar()
    {
        var id = GravarUsuario(_localAtivo);
        Logar(Guid.NewGuid());

        await Assert.ThrowsAsync<PermissaoNegadaException>(
            () =>
                _service.Update(
                    id,
                    new UsuarioRequestUpdateDto { Nome = "Nome novo", SenhaHash = SenhaNova }
                )
        );

        VerificarNadaMudou(id);
    }

    [Fact]
    public async Task Update_AdministradorTrocaEmailDeOutraPessoa_LancaPermissaoNegadaExceptionSemGravar()
    {
        var id = GravarUsuario(_localAtivo);
        Logar(Guid.NewGuid());

        await Assert.ThrowsAsync<PermissaoNegadaException>(
            () =>
                _service.Update(
                    id,
                    new UsuarioRequestUpdateDto { Nome = "Nome novo", Email = OutroEmail }
                )
        );

        VerificarNadaMudou(id);
    }

    // O front reenvia o e-mail atual ao editar o nome.
    [Theory]
    [InlineData(Email)]
    [InlineData("ALVO@Example.com")]
    [InlineData("  alvo@example.com ")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public async Task Update_AdministradorSemMudarEmail_GravaNomeEPreservaEmailESenha(string? email)
    {
        var id = GravarUsuario(_localAtivo);
        Logar(Guid.NewGuid());

        await _service.Update(id, new UsuarioRequestUpdateDto { Nome = "Nome novo", Email = email });

        var gravado = Ler(id);
        Assert.Equal("Nome novo", gravado.Nome);
        Assert.Equal(Email, gravado.Email);
        Assert.Equal(HashAtual, gravado.SenhaHash);
    }

    // 404 mesmo com senha e e-mail: um 403 confirmaria que a pessoa existe.
    [Fact]
    public async Task Update_AdministradorSobreUsuarioDeOutroLocal_LancaKeyNotFoundExceptionSemGravar()
    {
        var id = GravarUsuario(_outroLocal);
        Logar(Guid.NewGuid());

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () =>
                _service.Update(
                    id,
                    new UsuarioRequestUpdateDto
                    {
                        Nome = "Nome novo",
                        Email = OutroEmail,
                        SenhaHash = SenhaNova,
                    }
                )
        );

        VerificarNadaMudou(id);
    }

    [Theory]
    [InlineData(true)] // SuperAdmin sobre outra pessoa
    [InlineData(false)] // a própria pessoa
    public async Task Update_SuperAdminOuAPropriaPessoa_TrocaEmailESenha(bool superAdmin)
    {
        var id = GravarUsuario(_localAtivo);
        if (superAdmin)
            Logar(Guid.NewGuid(), Role.SuperAdmin);
        else
            Logar(id);

        await _service.Update(
            id,
            new UsuarioRequestUpdateDto { Email = OutroEmail, SenhaHash = SenhaNova }
        );

        var gravado = Ler(id);
        Assert.Equal(OutroEmail, gravado.Email);
        Assert.True(BCrypt.Net.BCrypt.Verify(SenhaNova, gravado.SenhaHash));
    }

    // CPF: clientes antigos ainda o enviam. O campo a mais é ignorado e nada é gravado.

    private static T Desserializar<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, new JsonOptions().JsonSerializerOptions)!;

    private void GravarConvite(string token) =>
        Gravar(
            new ConviteToken
            {
                Id = Guid.NewGuid(),
                Email = OutroEmail,
                Role = Role.Usuario,
                Perfil = Perfil.Operador,
                LocalId = _localAtivo,
                TokenHash = TokenHasher.Hash(token),
                ExpiraEm = DateTime.MaxValue,
            }
        );

    private void VerificarCriadoSemCpf()
    {
        using var contexto = _banco.NovoContexto();
        var criado = contexto.Usuarios.Single(u => u.Email == OutroEmail);
        Assert.Equal("Pessoa Nova", criado.Nome);
        Assert.Null(criado.Cpf);
    }

    [Fact]
    public async Task Create_JsonComCpf_CriaUsuarioSemCpf()
    {
        Logar(Guid.NewGuid(), Role.SuperAdmin);
        var dto = Desserializar<UsuarioRequestDto>(
            $$"""{"nome":"Pessoa Nova","email":"{{OutroEmail}}","cpf":"{{Cpf}}","senhaHash":"{{SenhaNova}}","role":1}"""
        );

        await _service.Create(dto);

        VerificarCriadoSemCpf();
    }

    [Fact]
    public async Task Update_JsonComCpf_NaoMudaOCpfGravado()
    {
        var id = GravarUsuario(_localAtivo);
        Logar(Guid.NewGuid());
        var dto = Desserializar<UsuarioRequestUpdateDto>(
            """{"nome":"Nome novo","email":null,"cpf":"11111111111"}"""
        );

        await _service.Update(id, dto);

        Assert.Equal("Nome novo", Ler(id).Nome);
        Assert.Equal(Cpf, Ler(id).Cpf);
    }

    [Fact]
    public async Task CompletarConvite_JsonComCpf_CriaUsuarioSemCpf()
    {
        GravarConvite("token-de-teste");
        var dto = Desserializar<CompletarConviteRequestDto>(
            $$"""{"token":"token-de-teste","nome":"Pessoa Nova","cpf":"{{Cpf}}","senha":"{{SenhaNova}}","aceiteTermos":true}"""
        );

        await _service.CompletarConvite(dto);

        VerificarCriadoSemCpf();
    }

    [Fact]
    public async Task CompletarCadastroGoogle_JsonComCpf_CriaUsuarioSemCpf()
    {
        GravarConvite("token-de-teste");
        var request = Desserializar<CompletarConviteGoogleRequest>(
            $$"""{"idToken":"id-token","cpf":"{{Cpf}}","aceiteTermos":true}"""
        );
        var validador = new Mock<IGoogleTokenValidator>();
        validador
            .Setup(v => v.ValidarAsync("id-token"))
            .ReturnsAsync(new GoogleTokenPayload(OutroEmail, "Pessoa Nova", true));
        var tokens = new Mock<ITokenService>();
        tokens
            .Setup(t => t.GerarTokenAsync(It.IsAny<Usuario>()))
            .ReturnsAsync(new AuthTokenResult("acesso", "refresh", _localAtivo, Perfil.Operador));

        var resultado = await new GoogleAuthService(
            validador.Object,
            _service,
            tokens.Object,
            new Mock<IConfiguration>().Object
        ).CompletarCadastroAsync(request.IdToken, request.AceiteTermos);

        Assert.True(resultado.Sucesso);
        VerificarCriadoSemCpf();
    }

    // Novo aceite dos termos

    [Fact]
    public async Task AceitarTermos_ContaComVersaoAnterior_GravaVersaoAtual()
    {
        var id = GravarUsuario(_localAtivo);

        await _service.AceitarTermos(id);

        Assert.Equal("1.1", Ler(id).TermosAceitosVersao);
    }

    // Conta de SuperAdmin: o vínculo com o Local não dá ao Administrador poder sobre ela.

    public static TheoryData<UsuarioRequestUpdateDto> EdicoesDeSuperAdmin() =>
        new()
        {
            new UsuarioRequestUpdateDto { Nome = "Nome novo" },
            new UsuarioRequestUpdateDto { Role = Role.Usuario },
            new UsuarioRequestUpdateDto
            {
                Nome = "Nome novo",
                Email = OutroEmail,
                SenhaHash = SenhaNova,
                Role = Role.Usuario,
            },
        };

    [Theory]
    [MemberData(nameof(EdicoesDeSuperAdmin), DisableDiscoveryEnumeration = true)]
    public async Task Update_AdministradorSobreSuperAdminDoMesmoLocal_LancaPermissaoNegadaExceptionSemGravar(
        UsuarioRequestUpdateDto dto
    )
    {
        var id = GravarUsuario(_localAtivo, role: Role.SuperAdmin);
        Logar(Guid.NewGuid());

        await Assert.ThrowsAsync<PermissaoNegadaException>(() => _service.Update(id, dto));

        VerificarNadaMudou(id, Role.SuperAdmin);
    }

    // Vale para qualquer papel pedido: outra resposta confirmaria que a conta existe.
    [Theory]
    [InlineData(null)]
    [InlineData(Role.Usuario)]
    [InlineData(Role.SuperAdmin)]
    public async Task Update_AdministradorSobreSuperAdminDeOutroLocal_LancaKeyNotFoundExceptionSemGravar(
        Role? novoPapel
    )
    {
        var id = GravarUsuario(_outroLocal, role: Role.SuperAdmin);
        Logar(Guid.NewGuid());

        await Assert.ThrowsAsync<KeyNotFoundException>(
            () =>
                _service.Update(
                    id,
                    new UsuarioRequestUpdateDto { Nome = "Nome novo", Role = novoPapel }
                )
        );

        VerificarNadaMudou(id, Role.SuperAdmin);
    }

    [Fact]
    public async Task Update_SuperAdminSobreOutroSuperAdmin_GravaNome()
    {
        var id = GravarUsuario(_outroLocal, role: Role.SuperAdmin);
        Logar(Guid.NewGuid(), Role.SuperAdmin);

        await _service.Update(id, new UsuarioRequestUpdateDto { Nome = "Nome novo" });

        var gravado = Ler(id);
        Assert.Equal("Nome novo", gravado.Nome);
        Assert.Equal(Role.SuperAdmin, gravado.Role);
        Assert.Equal(HashAtual, gravado.SenhaHash);
    }

    [Fact]
    public async Task Update_AdministradorPromoveUsuarioASuperAdmin_LancaInvalidOperationExceptionSemGravar()
    {
        var id = GravarUsuario(_localAtivo);
        Logar(Guid.NewGuid());

        await Assert.ThrowsAsync<InvalidOperationException>(
            () =>
                _service.Update(
                    id,
                    new UsuarioRequestUpdateDto { Nome = "Nome novo", Role = Role.SuperAdmin }
                )
        );

        VerificarNadaMudou(id);
    }

    // Cadastro com senha: só o SuperAdmin. O Administrador usa o convite.

    private static UsuarioRequestDto DadosCadastro(
        string email = OutroEmail,
        Guid? localId = null,
        Perfil? perfil = null
    ) =>
        new()
        {
            Nome = "Pessoa Nova",
            Email = email,
            SenhaHash = SenhaNova,
            Role = Role.Usuario,
            LocalId = localId,
            Perfil = perfil,
        };

    // Mesma resposta com e-mail livre ou já usado: não revela que a conta existe.
    [Fact]
    public async Task Create_Administrador_LancaPermissaoNegadaExceptionSemGravarNemRevelarConta()
    {
        GravarUsuario(_outroLocal);
        Logar(Guid.NewGuid());

        var livre = await Assert.ThrowsAsync<PermissaoNegadaException>(
            () => _service.Create(DadosCadastro(OutroEmail, _localAtivo))
        );
        var jaUsado = await Assert.ThrowsAsync<PermissaoNegadaException>(
            () => _service.Create(DadosCadastro(Email, _localAtivo))
        );

        Assert.Equal(livre.Message, jaUsado.Message);
        using var contexto = _banco.NovoContexto();
        Assert.Equal(1, contexto.Usuarios.Count());
        Assert.Equal(1, contexto.UsuariosLocal.Count());
    }

    [Theory]
    [InlineData(true, Perfil.Administrador, Perfil.Administrador, true)]
    [InlineData(true, null, Perfil.Administrador, true)] // o perfil padrão é Administrador
    [InlineData(true, Perfil.Operador, Perfil.Operador, false)]
    [InlineData(false, Perfil.Administrador, Perfil.Administrador, false)]
    public async Task Create_SuperAdmin_CriaContaEVinculo(
        bool comLocal,
        Perfil? perfil,
        Perfil perfilEsperado,
        bool administradorPai
    )
    {
        // O Local ativo do SuperAdmin não é herdado: vale só o que vem no dto.
        Logar(Guid.NewGuid(), Role.SuperAdmin);
        Guid? localId = comLocal ? _outroLocal : null;

        var resposta = await _service.Create(DadosCadastro(localId: localId, perfil: perfil));

        using var contexto = _banco.NovoContexto();
        var usuario = contexto.Usuarios.Single();
        Assert.Equal(resposta.Id, usuario.Id);
        Assert.Equal(OutroEmail, usuario.Email);
        var vinculo = contexto.UsuariosLocal.Single();
        Assert.Equal(usuario.Id, vinculo.UsuarioId);
        Assert.Equal(localId, vinculo.LocalId);
        Assert.Equal(perfilEsperado, vinculo.Perfil);
        Assert.Equal(administradorPai, vinculo.EhAdministradorPai);
    }
}
