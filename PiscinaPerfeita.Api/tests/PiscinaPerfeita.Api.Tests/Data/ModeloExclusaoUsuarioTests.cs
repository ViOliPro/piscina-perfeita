using Microsoft.EntityFrameworkCore;
using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Data;

// Lê o modelo do EF com o provider real, sem abrir conexão.
public class ModeloExclusaoUsuarioTests
{
    private static PiscinaPerfeitaContext CriarContexto() =>
        new(
            new DbContextOptionsBuilder<PiscinaPerfeitaContext>()
                .UseNpgsql("Host=servidor.invalid")
                .Options,
            new Mock<IAuthenticatedUser>().Object
        );

    [Theory]
    [InlineData(typeof(Piscina))]
    [InlineData(typeof(Analise))]
    [InlineData(typeof(Estoque))]
    [InlineData(typeof(MovimentacaoEstoque))]
    [InlineData(typeof(AplicacaoProduto))]
    public void Modelo_FkDoHistoricoParaUsuario_EhRestrict(Type entidade)
    {
        using var contexto = CriarContexto();

        var fk = Assert.Single(
            contexto.Model.FindEntityType(entidade)!.GetForeignKeys(),
            f => f.PrincipalEntityType.ClrType == typeof(Usuario)
        );

        Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
    }

    // Um filtro global em Usuario esconderia o histórico das contas desativadas.
    [Fact]
    public void Modelo_Usuario_NaoTemFiltroGlobal()
    {
        using var contexto = CriarContexto();

        Assert.Empty(contexto.Model.FindEntityType(typeof(Usuario))!.GetDeclaredQueryFilters());
    }
}
