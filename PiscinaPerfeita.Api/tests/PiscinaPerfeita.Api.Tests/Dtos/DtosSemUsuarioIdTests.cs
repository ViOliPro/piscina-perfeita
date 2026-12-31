using PiscinaPerfeita.Api.Dtos.Request;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Dtos;

// Regra da etapa 0: o responsável por análise, estoque, inventário e piscina é o
// usuário autenticado. Por isso esses DTOs não podem expor UsuarioId para o cliente.
// Teste por reflexão: se alguém readicionar a propriedade, o teste falha.
public class DtosSemUsuarioIdTests
{
    [Fact]
    public void AnaliseRequestDto_NaoExpoeUsuarioId()
    {
        var propriedade = typeof(AnaliseRequestDto).GetProperty("UsuarioId");

        Assert.Null(propriedade);
    }

    [Fact]
    public void EstoqueRequestDto_NaoExpoeUsuarioId()
    {
        var propriedade = typeof(EstoqueRequestDto).GetProperty("UsuarioId");

        Assert.Null(propriedade);
    }

    [Fact]
    public void ContagemInventarioRequestDto_NaoExpoeUsuarioId()
    {
        var propriedade = typeof(ContagemInventarioRequestDto).GetProperty("UsuarioId");

        Assert.Null(propriedade);
    }

    [Fact]
    public void PiscinaRequestDto_NaoExpoeUsuarioId()
    {
        var propriedade = typeof(PiscinaRequestDto).GetProperty("UsuarioId");

        Assert.Null(propriedade);
    }
}
