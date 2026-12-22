using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>
/// Each migration applies whole or not at all. A step that EF Core runs outside the transaction, such as the table rebuild
/// SQLite needs to add a foreign key to an existing table, would leave a half-updated database if the server stopped there.
/// </summary>
public sealed class MigrationTransactionTests
{
    [Fact]
    public void Migrate_WhenEveryMigrationIsApplied_RunsEachStepInsideItsTransaction()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var services = new ServiceCollection().AddTidholdIdentitySchema().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<TidholdDbContext>()
            .UseSqlite(connection)
            .UseApplicationServiceProvider(services)
            .ConfigureWarnings(warnings => warnings.Throw(RelationalEventId.NonTransactionalMigrationOperationWarning))
            .Options;
        using var context = new TidholdDbContext(options);

        var migrate = () => context.Database.Migrate();

        migrate.Should().NotThrow();
    }
}
