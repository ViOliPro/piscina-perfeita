using Moq;
using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Depositos;
using PiscinaPerfeita.Api.Repository.Estoques;
using PiscinaPerfeita.Api.Repository.Produtos;
using PiscinaPerfeita.Api.Repository.Usuarios;
using PiscinaPerfeita.Api.Service.Estoques;
using Xunit;

namespace PiscinaPerfeita.Api.Tests.Service.Estoques;

// Regra da etapa 0: o responsável pelo estoque é sempre o usuário autenticado,
// nunca um UsuarioId vindo do cliente.
public class EstoqueServiceTests
{
    private readonly Mock<IEstoqueRepository> _estoqueRepository = new();
    private readonly Mock<IProdutoRepository> _produtoRepository = new();
    private readonly Mock<IDepositoRepository> _depositoRepository = new();
    private readonly Mock<IUsuarioRepository> _usuarioRepository = new();
    private readonly Mock<IAuthenticatedUser> _user = new();
    private readonly EstoqueService _service;

    public EstoqueServiceTests()
    {
        _service = new EstoqueService(
            _estoqueRepository.Object,
            _produtoRepository.Object,
            _depositoRepository.Object,
            _usuarioRepository.Object,
            _user.Object
        );
    }

    private void PrepararProdutoEDeposito(Guid produtoId, Guid depositoId)
    {
        _produtoRepository
            .Setup(r => r.GetById(produtoId))
            .ReturnsAsync(
                new ProdutoResponseDto { Id = produtoId, Nome = "Cloro", UnidadeMedida = "L" }
            );
        _depositoRepository
            .Setup(r => r.GetById(depositoId))
            .ReturnsAsync(new DepositoResponseDto { Id = depositoId, Nome = "Depósito A" });
    }

    [Fact]
    public async Task Create_DtoSemUsuarioId_AtribuiEstoqueAoUsuarioAutenticado()
    {
        var usuarioAutenticado = Guid.NewGuid();
        var produtoId = Guid.NewGuid();
        var depositoId = Guid.NewGuid();

        _user.Setup(u => u.GetUserId()).Returns(usuarioAutenticado);
        PrepararProdutoEDeposito(produtoId, depositoId);

        var dto = new EstoqueRequestDto
        {
            ProdutoId = produtoId,
            DepositoId = depositoId,
            QuantidadeAtual = 10m,
        };

        await _service.Create(dto);

        _estoqueRepository.Verify(
            r => r.Create(It.Is<Estoque>(e => e.UsuarioId == usuarioAutenticado)),
            Times.Once
        );
    }

    [Fact]
    public async Task Update_DtoSemUsuarioId_AtribuiAlteracaoAoUsuarioAutenticado()
    {
        var usuarioAutenticado = Guid.NewGuid();
        var estoqueId = Guid.NewGuid();
        var produtoId = Guid.NewGuid();
        var depositoId = Guid.NewGuid();

        _user.Setup(u => u.GetUserId()).Returns(usuarioAutenticado);
        _estoqueRepository
            .Setup(r => r.GetById(estoqueId))
            .ReturnsAsync(new EstoqueResponseDto { Id = estoqueId });
        _usuarioRepository
            .Setup(r => r.GetById(usuarioAutenticado))
            .ReturnsAsync(new Usuario { Id = usuarioAutenticado, Nome = "Operador" });
        PrepararProdutoEDeposito(produtoId, depositoId);

        var dto = new EstoqueRequestDto
        {
            ProdutoId = produtoId,
            DepositoId = depositoId,
            QuantidadeAtual = 12m,
        };

        var resultado = await _service.Update(estoqueId, dto);

        _estoqueRepository.Verify(
            r =>
                r.Update(
                    estoqueId,
                    It.Is<Estoque>(e => e.UsuarioId == usuarioAutenticado)
                ),
            Times.Once
        );
        Assert.Equal(usuarioAutenticado, resultado.Usuario?.Id);
    }
}
