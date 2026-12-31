using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Moq;
using PiscinaPerfeita.Api.Data;
using PiscinaPerfeita.Api.Helpers.Authenticated;

namespace PiscinaPerfeita.Api.Tests.Data;

// Banco SQLite em memória com o modelo real, para testar repositórios que usam
// ExecuteUpdate/ExecuteDelete (o provider InMemory não suporta).
// Não prova o SQL do PostgreSQL, as migrations, o schema nem a execution strategy com
// nova tentativa. ToLower no SQLite só converte ASCII.
public sealed class BancoSqlite : IDisposable
{
    private readonly SqliteConnection _conexao = new("Data Source=:memory:");

    public Mock<IAuthenticatedUser> User { get; } = new();

    public BancoSqlite(Guid localAtivo)
    {
        User.Setup(u => u.GetLocalId()).Returns(localAtivo);
        _conexao.Open();
        using var contexto = NovoContexto();
        contexto.Database.EnsureCreated();
    }

    // Um contexto por uso: ExecuteUpdate não atualiza entidades já rastreadas.
    public PiscinaPerfeitaContext NovoContexto() =>
        new(
            new DbContextOptionsBuilder<PiscinaPerfeitaContext>()
                .UseSqlite(_conexao)
                .ReplaceService<IModelCustomizer, ModeloSemDefaultsDoPostgres>()
                .Options,
            User.Object
        );

    public void Dispose() => _conexao.Dispose();

    // Só tira os DEFAULT em SQL do PostgreSQL (gen_random_uuid, now() at time zone).
    private sealed class ModeloSemDefaultsDoPostgres(ModelCustomizerDependencies dependencies)
        : RelationalModelCustomizer(dependencies)
    {
        public override void Customize(ModelBuilder modelBuilder, DbContext context)
        {
            base.Customize(modelBuilder, context);

            foreach (var entidade in modelBuilder.Model.GetEntityTypes())
            foreach (var propriedade in entidade.GetProperties())
                if (propriedade.GetDefaultValueSql() != null)
                    propriedade.SetDefaultValueSql(null);
        }
    }
}
