using Moq;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Analises;
using PiscinaPerfeita.Api.Repository.AplicacoesProduto;
using PiscinaPerfeita.Api.Repository.Depositos;
using PiscinaPerfeita.Api.Repository.Estoques;
using PiscinaPerfeita.Api.Repository.Piscinas;
using PiscinaPerfeita.Api.Repository.Produtos;
using PiscinaPerfeita.Api.Service.Audit;
using PiscinaPerfeita.Api.Service.AplicacoesProduto;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.AplicacoesProduto;

// Regra da etapa 0: a aplicação é atribuída ao usuário autenticado, nunca a um UsuarioId
// vindo do cliente.
public class AplicacaoProdutoServiceTests
{
    private readonly Mock<IAplicacaoProdutoRepository> _aplicacaoRepository = new();
    private readonly Mock<IEstoqueRepository> _estoqueRepository = new();
    private readonly Mock<IPiscinaRepository> _piscinaRepository = new();
    private readonly Mock<IProdutoRepository> _produtoRepository = new();
    private readonly Mock<IDepositoRepository> _depositoRepository = new();
    private readonly Mock<IAnaliseRepository> _analiseRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly Mock<IAuditService> _audit = new();
    private readonly AplicacaoProdutoService _service;

    public AplicacaoProdutoServiceTests()
    {
        _service = new AplicacaoProdutoService(
            _aplicacaoRepository.Object,
            _estoqueRepository.Object,
            _piscinaRepository.Object,
            _produtoRepository.Object,
            _depositoRepository.Object,
            _analiseRepository.Object,
            _user.Object,
            _audit.Object
        );
    }

    [Fact]
    public async Task Create_DtoSemUsuarioId_AtribuiAplicacaoAoUsuarioAutenticado()
    {
        var usuarioAutenticado = Guid.NewGuid();
        var piscinaId = Guid.NewGuid();
        var produtoId = Guid.NewGuid();
        var depositoId = Guid.NewGuid();
        var estoqueId = Guid.NewGuid();

        _user.Setup(u => u.GetUserId()).Returns(usuarioAutenticado);
        _piscinaRepository
            .Setup(r => r.GetById(piscinaId))
            .ReturnsAsync(new PiscinaResponseDto { Id = piscinaId, Nome = "Piscina Teste" });
        _produtoRepository
            .Setup(r => r.GetById(produtoId))
            .ReturnsAsync(
                new ProdutoResponseDto { Id = produtoId, Nome = "Cloro", UnidadeMedida = "L" }
            );
        _depositoRepository
            .Setup(r => r.GetById(depositoId))
            .ReturnsAsync(new DepositoResponseDto { Id = depositoId, Nome = "Depósito A" });
        _estoqueRepository
            .Setup(r => r.GetEntidadeByProdutoEDeposito(produtoId, depositoId))
            .ReturnsAsync(
                new Estoque
                {
                    Id = estoqueId,
                    ProdutoId = produtoId,
                    DepositoId = depositoId,
                    QuantidadeAtual = 10m,
                }
            );

        AplicacaoProduto? aplicacaoGravada = null;
        MovimentacaoEstoque? movimentacaoGravada = null;
        _aplicacaoRepository
            .Setup(r =>
                r.Create(
                    It.IsAny<AplicacaoProduto>(),
                    It.IsAny<MovimentacaoEstoque>(),
                    estoqueId,
                    It.IsAny<decimal>()
                )
            )
            .Callback<AplicacaoProduto, MovimentacaoEstoque, Guid, decimal>(
                (aplicacao, movimentacao, _, _) =>
                {
                    aplicacaoGravada = aplicacao;
                    movimentacaoGravada = movimentacao;
                }
            )
            .Returns(Task.CompletedTask);

        var dto = new AplicacaoProdutoRequestDto
        {
            PiscinaId = piscinaId,
            ProdutoId = produtoId,
            DepositoId = depositoId,
            Quantidade = 1m,
        };

        var resultado = await _service.Create(dto);

        _user.Verify(u => u.GetUserId(), Times.AtLeastOnce);
        Assert.NotNull(aplicacaoGravada);
        Assert.NotNull(movimentacaoGravada);
        Assert.Equal(usuarioAutenticado, aplicacaoGravada!.UsuarioId);
        Assert.Equal(usuarioAutenticado, movimentacaoGravada!.UsuarioId);
        Assert.Equal(usuarioAutenticado, resultado.Usuario?.Id);
    }
}
