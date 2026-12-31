using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Depositos;
using PiscinaPerfeita.Api.Repository.Estoques;
using PiscinaPerfeita.Api.Repository.MovimentacoesEstoque;
using PiscinaPerfeita.Api.Repository.Piscinas;
using PiscinaPerfeita.Api.Repository.Produtos;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Service.MovimentacoesEstoque;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.MovimentacoesEstoque;

// Regra da etapa 0: o responsável pelo ajuste de inventário é o usuário autenticado.
public class MovimentacaoServiceTests
{
    private readonly Mock<IMovimentacaoRepository> _movimentacaoRepository = new();
    private readonly Mock<IEstoqueRepository> _estoqueRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly Mock<IUsuarioRepository> _usuarioRepository = new();
    private readonly Mock<IPiscinaRepository> _piscinaRepository = new();
    private readonly Mock<IProdutoRepository> _produtoRepository = new();
    private readonly Mock<IDepositoRepository> _depositoRepository = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();
    private readonly MovimentacaoService _service;

    public MovimentacaoServiceTests()
    {
        _unitOfWork
            .Setup(u => u.ExecuteAsync(It.IsAny<Func<Task>>()))
            .Returns((Func<Task> operacao) => operacao());

        _service = new MovimentacaoService(
            _movimentacaoRepository.Object,
            _estoqueRepository.Object,
            _user.Object,
            _usuarioRepository.Object,
            _piscinaRepository.Object,
            _produtoRepository.Object,
            _depositoRepository.Object,
            _unitOfWork.Object
        );
    }

    private void PrepararDepositoEProduto(Guid depositoId, Guid produtoId)
    {
        _depositoRepository
            .Setup(r => r.GetById(depositoId))
            .ReturnsAsync(new DepositoResponseDto { Id = depositoId, Nome = "Depósito A" });
        _produtoRepository
            .Setup(r => r.GetById(produtoId))
            .ReturnsAsync(
                new ProdutoResponseDto { Id = produtoId, Nome = "Cloro", UnidadeMedida = "L" }
            );
    }

    // Sem saldo prévio: o estoque é criado já com a contagem, e o responsável é o usuário autenticado.
    [Fact]
    public async Task RegistrarContagemInventario_ProdutoSemEstoque_CriaEstoqueComUsuarioAutenticado()
    {
        var usuarioAutenticado = Guid.NewGuid();
        var depositoId = Guid.NewGuid();
        var produtoId = Guid.NewGuid();

        _user.Setup(u => u.GetUserId()).Returns(usuarioAutenticado);
        PrepararDepositoEProduto(depositoId, produtoId);
        _estoqueRepository
            .Setup(r => r.GetEntidadeByProdutoEDeposito(produtoId, depositoId))
            .ReturnsAsync((Estoque?)null);

        var dto = new ContagemInventarioRequestDto
        {
            DepositoId = depositoId,
            Itens = new List<ContagemInventarioItemRequestDto>
            {
                new() { ProdutoId = produtoId, QuantidadeContada = 7m },
            },
        };

        await _service.RegistrarContagemInventario(dto);

        _estoqueRepository.Verify(
            r => r.Create(It.Is<Estoque>(e => e.UsuarioId == usuarioAutenticado)),
            Times.Once
        );
    }

    // Com saldo prévio divergente: a movimentação de ajuste é do usuário autenticado.
    [Fact]
    public async Task RegistrarContagemInventario_ProdutoComDivergencia_MovimentacaoComUsuarioAutenticado()
    {
        var usuarioAutenticado = Guid.NewGuid();
        var depositoId = Guid.NewGuid();
        var produtoId = Guid.NewGuid();
        var estoqueId = Guid.NewGuid();

        _user.Setup(u => u.GetUserId()).Returns(usuarioAutenticado);
        PrepararDepositoEProduto(depositoId, produtoId);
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

        var dto = new ContagemInventarioRequestDto
        {
            DepositoId = depositoId,
            Itens = new List<ContagemInventarioItemRequestDto>
            {
                new() { ProdutoId = produtoId, QuantidadeContada = 7m },
            },
        };

        await _service.RegistrarContagemInventario(dto);

        _movimentacaoRepository.Verify(
            r =>
                r.CreateComAtualizacaoEstoque(
                    It.Is<MovimentacaoEstoque>(m => m.UsuarioId == usuarioAutenticado),
                    estoqueId,
                    7m
                ),
            Times.Once
        );
    }
}
