using PiscinaPerfeita.Api.Dtos.Request;
using PiscinaPerfeita.Api.Dtos.Response;
using PiscinaPerfeita.Api.Helpers.Authenticated;
using PiscinaPerfeita.Api.Models;
using PiscinaPerfeita.Api.Repository.Estoques;
using PiscinaPerfeita.Api.Repository.Produtos;
using PiscinaPerfeita.Api.Repository.Depositos;
using PiscinaPerfeita.Api.Repository.Usuarios;


namespace PiscinaPerfeita.Api.Service.Estoques
{
    public class EstoqueService : IEstoqueService
    {
        private readonly IEstoqueRepository _estoqueRepository;
        private readonly IProdutoRepository _produtoRepository;
        private readonly IDepositoRepository _depositoRepository;
        private readonly IUsuarioRepository _usuarioRepository;
        private readonly IAuthenticatedUser _user;

        public EstoqueService(
            IEstoqueRepository estoqueRepository,
            IProdutoRepository produtoRepository,
            IDepositoRepository depositoRepository,
            IUsuarioRepository usuarioRepository,
        IAuthenticatedUser user
        )
        {
            _estoqueRepository =
                estoqueRepository ?? throw new ArgumentNullException(nameof(estoqueRepository));
            _produtoRepository =
                produtoRepository ?? throw new ArgumentNullException(nameof(produtoRepository));
            _depositoRepository =
                depositoRepository ?? throw new ArgumentNullException(nameof(depositoRepository));
            _usuarioRepository =
                usuarioRepository ?? throw new ArgumentNullException(nameof(usuarioRepository));
            _user = user ?? throw new ArgumentNullException(nameof(user));
        }

        private enum StatusEstoque
        {
            baixo,
            normal,
            alerta,
            todos
        }

        // Implementação dos métodos do serviço
        // Cada método chama o repositório correspondente e transforma os dados em DTOs de resposta
        public async Task<List<EstoqueResponseDto>> Show(String? status)
        {
            if (string.IsNullOrWhiteSpace(status) ||
                !Enum.TryParse<StatusEstoque>(status, ignoreCase: true, out var statusEstoque))
            {
                status = StatusEstoque.todos.ToString();
            }
            else
            {
                status = statusEstoque.ToString();
            }

            return await _estoqueRepository.Show(status);
        }

        // O método GetById busca um estoque específico pelo ID e retorna um DTO de resposta
        public async Task<EstoqueResponseDto> GetById(Guid id)
        {
            var estoque = await _estoqueRepository.GetById(id);

            if (estoque == null)
                throw new KeyNotFoundException($"Não foi encontrado um estoque com o id {id}");

            return estoque;
        }

        // O método Create recebe um DTO de requisição, cria um novo estoque e retorna um DTO de resposta
        public async Task<EstoqueResponseDto> Create(EstoqueRequestDto dto)
        {
            var produtoDb = await _produtoRepository.GetById(dto.ProdutoId);
            if (produtoDb == null)
                throw new KeyNotFoundException(
                    $"Não foi encontrado um produto com o id {dto.ProdutoId}"
                );

            var depositoDb = await _depositoRepository.GetById(dto.DepositoId);
            if (depositoDb == null)
                throw new KeyNotFoundException(
                    $"Não foi encontrado um deposito com o id {dto.DepositoId}"
                );
            
            ValidarMinimoEIdeal(dto.QuantidadeMinima, dto.EstoqueIdeal);

            var estoque = new Estoque
            {
                ProdutoId = dto.ProdutoId,
                UsuarioId = _user.GetUserId(),
                DepositoId = dto.DepositoId,
                QuantidadeAtual = dto.QuantidadeAtual,
                QuantidadeMinima = dto.QuantidadeMinima ?? 5,
                EstoqueIdeal = dto.EstoqueIdeal,
            };

            await _estoqueRepository.Create(estoque);

            return new EstoqueResponseDto
            {
                Id = estoque.Id,
                QuantidadeAtual = estoque.QuantidadeAtual,
                QuantidadeMinima = estoque.QuantidadeMinima,
                EstoqueIdeal = estoque.EstoqueIdeal,
                Deposito = new NomeIdDto(dto.DepositoId, depositoDb.Nome),

                Produto = new ProdutoEstoque
                {
                    Id = estoque.ProdutoId,
                    Nome = produtoDb.Nome,
                    UnidadeMedida = produtoDb.UnidadeMedida,
                },
            };
        }

        // O método Update recebe um ID e um DTO de requisição, atualiza o estoque correspondente e retorna um DTO de resposta
        public async Task<EstoqueResponseDto> Update(Guid id, EstoqueRequestDto dto)
        {
            var estoqueDb = await _estoqueRepository.GetById(id);
            if (estoqueDb == null)
            {
                throw new KeyNotFoundException($"Estoque com id {id} não encontrado.");
            }

            var produtoDb = await _produtoRepository.GetById(dto.ProdutoId);
            if (produtoDb == null)
                throw new KeyNotFoundException(
                    $"Não foi encontrado um produto com o id {dto.ProdutoId}"
                );

            var depositoDb = await _depositoRepository.GetById(dto.DepositoId);
            if (depositoDb == null)
                throw new KeyNotFoundException(
                    $"Não foi encontrado um deposito com o id {dto.DepositoId}"
                );

            // O responsável pela alteração é sempre quem está executando a ação.
            var usuarioId = _user.GetUserId();
            var usuarioDb = await _usuarioRepository.GetById(usuarioId);
            if (usuarioDb == null)
                throw new KeyNotFoundException(
                    $"Não foi encontrado um usuario com o id {usuarioId}"
                );

            // Bug corrigido: antes, se o DTO não trouxesse QuantidadeMinima/EstoqueIdeal
            // (ex.: front ainda não envia o campo), o valor existente era apagado
            // com null. Agora, campo ausente no DTO preserva o valor já salvo.
            var quantidadeMinima = dto.QuantidadeMinima ?? estoqueDb.QuantidadeMinima;
            var estoqueIdeal = dto.EstoqueIdeal ?? estoqueDb.EstoqueIdeal;

            ValidarMinimoEIdeal(quantidadeMinima, estoqueIdeal);

            var estoqueUpdated = new Estoque
            {
                Id = id,
                ProdutoId = dto.ProdutoId,
                DepositoId = dto.DepositoId,
                QuantidadeAtual = dto.QuantidadeAtual,
                QuantidadeMinima = quantidadeMinima,
                EstoqueIdeal = estoqueIdeal,
                UsuarioId = usuarioId,
            };

            await _estoqueRepository.Update(id, estoqueUpdated);

            return new EstoqueResponseDto
            {
                Id = estoqueDb.Id,
                QuantidadeAtual = estoqueDb.QuantidadeAtual,
                QuantidadeMinima = quantidadeMinima,
                EstoqueIdeal = estoqueIdeal,
                Deposito = new NomeIdDto(dto.DepositoId, depositoDb.Nome),
                Usuario = new NomeIdDto(usuarioId, usuarioDb.Nome),

                Produto = new ProdutoEstoque
                {
                    Id = estoqueUpdated.ProdutoId,
                    Nome = produtoDb.Nome,
                    UnidadeMedida = produtoDb.UnidadeMedida,
                },
            };
        }

        // Regra de negócio: quando os dois valores estão preenchidos, o estoque ideal
        // (quanto se quer ter após reabastecer) não pode ser menor ou igual ao
        // estoque mínimo (o gatilho de reposição) — senão a fórmula de compra
        // (EstoqueIdeal - QuantidadeAtual) perde o sentido.
        private static void ValidarMinimoEIdeal(decimal? quantidadeMinima, decimal? estoqueIdeal)
        {
            if (quantidadeMinima.HasValue && estoqueIdeal.HasValue && estoqueIdeal <= quantidadeMinima)
            {
                throw new ArgumentException(
                    "O estoque ideal deve ser maior que o estoque mínimo."
                );
            }
        }

        // O método Delete recebe um ID, verifica se o estoque existe e o exclui
        public async Task Delete(Guid id)
        {
            var estoqueDb = await _estoqueRepository.GetById(id);
            if (estoqueDb == null)
            {
                throw new KeyNotFoundException($"Estoque com id {id} não encontrado.");
            }

            await _estoqueRepository.Delete(id);
        }
    }
}
