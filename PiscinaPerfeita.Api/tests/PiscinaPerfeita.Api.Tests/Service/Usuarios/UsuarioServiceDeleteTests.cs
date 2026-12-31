using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Helpers;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository;
using PiscinaPerfeita.Api.Repository.Locais;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Repository.UsuariosLocal;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.Email;
using PiscinaPerfeita.Api.Service.Usuarios;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Usuarios;

// Administrador só remove o vínculo com o próprio Local; SuperAdmin desativa e anonimiza.
public class UsuarioServiceDeleteTests
{
    private const string Nome = "Fulano de Teste";
    private const string Email = "fulano@example.com";
    private const string Cpf = "00000000191";

    private readonly Mock<IUsuarioRepository> _usuarioRepository = new();
    private readonly Mock<IUsuarioLocalRepository> _usuarioLocalRepository = new();
    private readonly Mock<IRefreshTokenRepository> _refreshTokenRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly Mock<IAuditService> _audit = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly UsuarioService _service;

    private readonly Guid _logadoId = Guid.NewGuid();
    private readonly Guid _alvoId = Guid.NewGuid();
    private readonly Guid _localAtivo = Guid.NewGuid();

    // Escritas na ordem em que ocorreram; "fora:" marca as feitas fora da transação.
    private readonly List<string> _escritas = [];
    private readonly List<AuditEntry> _auditorias = [];
    private bool _emTransacao;

    public UsuarioServiceDeleteTests()
    {
        _unitOfWork
            .Setup(u => u.ExecuteAsync(It.IsAny<Func<Task>>()))
            .Returns(
                async (Func<Task> operacao) =>
                {
                    _emTransacao = true;
                    await operacao();
                    _emTransacao = false;
                }
            );
        _audit
            .Setup(a => a.WriteAsync(It.IsAny<AuditEntry>(), It.IsAny<CancellationToken>()))
            .Callback((AuditEntry entry, CancellationToken _) => _auditorias.Add(entry))
            .Returns(Task.CompletedTask);

        Registrar(_usuarioRepository.Setup(r => r.ApagarConvitesRecebidos(_alvoId)), "ApagarConvitesRecebidos");
        Registrar(_usuarioRepository.Setup(r => r.InvalidarConvitesEmitidos(_alvoId)), "InvalidarConvitesEmitidos");
        Registrar(_usuarioRepository.Setup(r => r.Anonimizar(_alvoId)), "Anonimizar");
        Registrar(_usuarioRepository.Setup(r => r.InvalidarPasswordResetTokens(_alvoId)), "InvalidarPasswordResetTokens");
        Registrar(_usuarioRepository.Setup(r => r.RotateSecurityStamp(_alvoId)), "RotateSecurityStamp");
        Registrar(_usuarioLocalRepository.Setup(r => r.DeleteAllByUsuario(_alvoId)), "DeleteAllByUsuario");
        Registrar(_usuarioLocalRepository.Setup(r => r.DeleteByUsuarioELocal(_alvoId, _localAtivo)), "DeleteByUsuarioELocal");
        Registrar(_refreshTokenRepository.Setup(r => r.RevokeAllByUsuario(_alvoId)), "RevokeAllByUsuario");

        _usuarioRepository
            .Setup(r => r.GetById(_alvoId))
            .ReturnsAsync(
                new Usuario
                {
                    Id = _alvoId,
                    Nome = Nome,
                    Email = Email,
                    Cpf = Cpf,
                }
            );

        _service = new UsuarioService(
            _usuarioRepository.Object,
            _user.Object,
            _usuarioLocalRepository.Object,
            new Mock<ILocalRepository>().Object,
            new Mock<IConfiguration>().Object,
            new Mock<IEmailService>().Object,
            _unitOfWork.Object,
            _refreshTokenRepository.Object,
            _audit.Object
        );
    }

    private void Registrar<T>(Moq.Language.Flow.ISetup<T, Task> setup, string nome)
        where T : class =>
        setup
            .Callback(() => _escritas.Add(_emTransacao ? nome : $"fora:{nome}"))
            .Returns(Task.CompletedTask);

    private void LogarAdministrador(Guid? localId)
    {
        _user.Setup(u => u.IsSuperAdmin()).Returns(false);
        _user.Setup(u => u.GetUserId()).Returns(_logadoId);
        _user
            .Setup(u => u.GetCurrentUser())
            .ReturnsAsync(
                new CurrentUser
                {
                    UserId = _logadoId,
                    LocalId = localId,
                    Role = Role.Usuario,
                    Perfil = Perfil.Administrador,
                }
            );
        if (localId.HasValue)
            _user.Setup(u => u.GetLocalId()).Returns(localId.Value);
        else
            _user
                .Setup(u => u.GetLocalId())
                .Throws(new UnauthorizedAccessException("Local do usuário não encontrado no sistema."));
    }

    private void LogarSuperAdmin()
    {
        _user.Setup(u => u.IsSuperAdmin()).Returns(true);
        _user.Setup(u => u.GetUserId()).Returns(_logadoId);
        _user
            .Setup(u => u.GetCurrentUser())
            .ReturnsAsync(new CurrentUser { UserId = _logadoId, Role = Role.SuperAdmin });
    }

    private void DefinirVinculoNoLocalAtivo(bool administradorPai = false) =>
        _usuarioLocalRepository
            .Setup(r => r.Vinculo(_alvoId, _localAtivo))
            .ReturnsAsync(
                new UsuarioLocal
                {
                    UsuarioId = _alvoId,
                    LocalId = _localAtivo,
                    EhAdministradorPai = administradorPai,
                }
            );

    // Nenhuma escrita, inclusive com outros argumentos, e nenhuma auditoria.
    private void VerificarNenhumaEscrita()
    {
        _unitOfWork.Verify(u => u.ExecuteAsync(It.IsAny<Func<Task>>()), Times.Never);
        Assert.Empty(_escritas);
        Assert.Empty(_auditorias);
        _usuarioLocalRepository.Verify(
            r => r.DeleteByUsuarioELocal(It.IsAny<Guid>(), It.IsAny<Guid>()),
            Times.Never
        );
        _usuarioRepository.Verify(r => r.Anonimizar(It.IsAny<Guid>()), Times.Never);
    }

    private void VerificarAuditoriaSemDadosPessoais(string action)
    {
        var entry = Assert.Single(_auditorias);
        Assert.Equal(action, entry.Action);
        Assert.Equal(_alvoId, entry.EntityId);

        var texto = $"{entry.Summary} {JsonSerializer.Serialize(entry.Payload)} {entry.UsuarioEmail}";
        Assert.DoesNotContain(Nome, texto);
        Assert.DoesNotContain(Email, texto);
        Assert.DoesNotContain(Cpf, texto);
    }

    // Administrador

    [Fact]
    public async Task Delete_Administrador_RemoveSoOVinculoDoLocalAtivoERotacionaSecurityStamp()
    {
        LogarAdministrador(_localAtivo);
        DefinirVinculoNoLocalAtivo();

        await _service.Delete(_alvoId);

        // Lista exata: não anonimiza, não apaga outros vínculos, sessões nem convites.
        Assert.Equal(["DeleteByUsuarioELocal", "RotateSecurityStamp"], _escritas);
    }

    [Fact]
    public async Task Delete_Administrador_AuditaSemDadosPessoais()
    {
        LogarAdministrador(_localAtivo);
        DefinirVinculoNoLocalAtivo();

        await _service.Delete(_alvoId);

        VerificarAuditoriaSemDadosPessoais(AuditActions.UsuarioRemoveLocal);
        Assert.Equal(_localAtivo, _auditorias[0].LocalId);
    }

    [Fact]
    public async Task Delete_AdministradorRemoveAdministradorPai_LancaPermissaoNegadaExceptionSemGravar()
    {
        LogarAdministrador(_localAtivo);
        DefinirVinculoNoLocalAtivo(administradorPai: true);

        await Assert.ThrowsAsync<PermissaoNegadaException>(() => _service.Delete(_alvoId));

        VerificarNenhumaEscrita();
    }

    // Vinculo() devolve o vínculo comum, mas existe outro, de Administrador Pai.
    [Fact]
    public async Task Delete_AdministradorPaiComVinculoDuplicado_LancaPermissaoNegadaExceptionSemGravar()
    {
        LogarAdministrador(_localAtivo);
        DefinirVinculoNoLocalAtivo(administradorPai: false);
        _usuarioLocalRepository
            .Setup(r => r.EhAdministradorPaiNoLocal(_alvoId, _localAtivo))
            .ReturnsAsync(true);

        await Assert.ThrowsAsync<PermissaoNegadaException>(() => _service.Delete(_alvoId));

        VerificarNenhumaEscrita();
    }

    [Fact]
    public async Task Delete_UsuarioDeOutroLocal_LancaKeyNotFoundExceptionSemGravar()
    {
        LogarAdministrador(_localAtivo);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.Delete(_alvoId));

        VerificarNenhumaEscrita();
    }

    [Fact]
    public async Task Delete_AdministradorSemLocalAtivo_LancaPermissaoNegadaExceptionSemGravar()
    {
        LogarAdministrador(localId: null);

        await Assert.ThrowsAsync<PermissaoNegadaException>(() => _service.Delete(_alvoId));

        VerificarNenhumaEscrita();
    }

    // SuperAdmin

    [Fact]
    public async Task Delete_SuperAdmin_ExecutaTodasAsOperacoesNaTransacao()
    {
        LogarSuperAdmin();

        await _service.Delete(_alvoId);

        Assert.Equal(
            new[]
            {
                "Anonimizar",
                "ApagarConvitesRecebidos",
                "DeleteAllByUsuario",
                "InvalidarConvitesEmitidos",
                "InvalidarPasswordResetTokens",
                "RevokeAllByUsuario",
            },
            _escritas.Order(StringComparer.Ordinal)
        );
    }

    // Anonimizar apaga o e-mail usado para achar os convites.
    [Fact]
    public async Task Delete_SuperAdmin_ApagaConvitesRecebidosAntesDeAnonimizar()
    {
        LogarSuperAdmin();

        await _service.Delete(_alvoId);

        var convites = _escritas.IndexOf("ApagarConvitesRecebidos");
        Assert.InRange(convites, 0, _escritas.IndexOf("Anonimizar") - 1);
    }

    [Fact]
    public async Task Delete_SuperAdmin_AuditaSemDadosPessoais()
    {
        LogarSuperAdmin();

        await _service.Delete(_alvoId);

        VerificarAuditoriaSemDadosPessoais(AuditActions.UsuarioDelete);
    }

    [Fact]
    public async Task Delete_SuperAdminNaPropriaConta_LancaInvalidOperationExceptionSemGravar()
    {
        LogarSuperAdmin();
        _user.Setup(u => u.GetUserId()).Returns(_alvoId);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.Delete(_alvoId));

        VerificarNenhumaEscrita();
    }

    // GetById do repositório não devolve conta desativada (ver UsuarioRepositoryTests),
    // então aqui inexistente e já desativado são o mesmo caso.
    [Fact]
    public async Task Delete_UsuarioInexistenteOuDesativado_LancaKeyNotFoundExceptionSemGravar()
    {
        LogarSuperAdmin();
        _usuarioRepository.Setup(r => r.GetById(_alvoId)).ReturnsAsync((Usuario?)null);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => _service.Delete(_alvoId));

        VerificarNenhumaEscrita();
    }

    // Própria pessoa. Os demais cenários estão em UsuarioServiceExcluirMinhaContaTests.

    private void LogarProprioAlvoSemSenha(params string[] locaisSemOutroAdministrador)
    {
        LogarAdministrador(_localAtivo);
        _user.Setup(u => u.GetUserId()).Returns(_alvoId);
        _usuarioRepository
            .Setup(r => r.GetPasswordById(_alvoId))
            .ReturnsAsync(new Usuario { Id = _alvoId, Role = Role.Usuario });
        Registrar(
            _usuarioLocalRepository.Setup(r => r.TravarLocaisAdministrados(_alvoId)),
            "TravarLocaisAdministrados"
        );
        _usuarioLocalRepository
            .Setup(r => r.LocaisSemOutroAdministrador(_alvoId))
            .Callback(() =>
                _escritas.Add(_emTransacao ? "Contagem" : "fora:Contagem")
            )
            .ReturnsAsync([.. locaisSemOutroAdministrador]);
    }

    // Contar antes de travar, ou fora da transação, deixaria dois Administradores se
    // excluírem ao mesmo tempo.
    [Fact]
    public async Task ExcluirMinhaConta_Sucesso_TravaEContaNaTransacaoAntesDeGravar()
    {
        LogarProprioAlvoSemSenha();

        await _service.ExcluirMinhaConta(new ExcluirMinhaContaRequestDto { Confirmacao = "EXCLUIR" });

        Assert.Equal(["TravarLocaisAdministrados", "Contagem"], _escritas.Take(2));
        Assert.Contains("Anonimizar", _escritas);
        Assert.DoesNotContain(_escritas, e => e.StartsWith("fora:"));
    }

    [Fact]
    public async Task ExcluirMinhaConta_UnicoAdministrador_NaoGravaNadaAposAContagem()
    {
        LogarProprioAlvoSemSenha("Local sem substituto");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () =>
                _service.ExcluirMinhaConta(
                    new ExcluirMinhaContaRequestDto { Confirmacao = "EXCLUIR" }
                )
        );

        Assert.Equal(["TravarLocaisAdministrados", "Contagem"], _escritas);
        Assert.Empty(_auditorias);
    }
}
