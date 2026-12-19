using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Accounts;

namespace Tidhold.Server.Data;

/// <summary>The single database of the instance: accounts and, in later lots, groups, shares and links.</summary>
internal sealed class TidholdDbContext(DbContextOptions<TidholdDbContext> options)
    : IdentityDbContext<TidholdUser, TidholdRole, Guid>(options)
{
    // Fixed values: seeded rows are part of the migrations, which must not change each time they are generated.
    private static readonly Guid AdministratorRoleId = new("5b1f3c0e-2d7a-4c1e-9a61-3f0c8e2b7d41");

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<TidholdRole>().HasData(new TidholdRole
        {
            Id = AdministratorRoleId,
            Name = AccountRoles.Administrator,
            NormalizedName = AccountRoles.Administrator.ToUpperInvariant(),
            ConcurrencyStamp = "administrator",
        });
    }
}
