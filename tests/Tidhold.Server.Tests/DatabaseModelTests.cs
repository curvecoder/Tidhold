using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

public sealed class DatabaseModelTests
{
    [Fact]
    public void CreateDbContext_WhenCalledByMigrationTooling_IncludesThePasskeyTable()
    {
        using var context = new TidholdDbContextDesignFactory().CreateDbContext([]);

        var tables = context.Model.GetEntityTypes().Select(entity => entity.GetTableName());

        tables.Should().Contain("AspNetUserPasskeys");
    }
}
