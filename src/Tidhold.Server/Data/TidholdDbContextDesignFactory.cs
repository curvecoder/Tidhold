using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Tidhold.Server.Data;

/// <summary>Lets <c>dotnet ef migrations add</c> build the model without starting the server, which needs a data directory.</summary>
internal sealed class TidholdDbContextDesignFactory : IDesignTimeDbContextFactory<TidholdDbContext>
{
    public TidholdDbContext CreateDbContext(string[] args)
    {
        // Identity chooses its tables from the options of the application's services. Without them it would generate
        // the schema of version 1, which has no passkey table.
        var services = new ServiceCollection().AddTidholdIdentitySchema().BuildServiceProvider();
        var options = new DbContextOptionsBuilder<TidholdDbContext>()
            .UseSqlite("Data Source=design-time.db")
            .UseApplicationServiceProvider(services)
            .Options;

        return new TidholdDbContext(options);
    }
}
