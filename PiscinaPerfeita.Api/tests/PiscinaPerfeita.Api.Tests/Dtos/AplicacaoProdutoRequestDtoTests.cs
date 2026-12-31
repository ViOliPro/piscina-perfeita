using PiscinaPerfeita.Api.Dtos.Request;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Dtos;

public class AplicacaoProdutoRequestDtoTests
{
    // Regra da etapa 0: o responsável pela aplicação é sempre o usuário autenticado,
    // então o DTO não pode mais expor UsuarioId para o cliente informar.
    [Fact]
    public void UsuarioId_NaoExisteNoDto()
    {
        var propriedade = typeof(AplicacaoProdutoRequestDto).GetProperty("UsuarioId");

        Assert.Null(propriedade);
    }
}
