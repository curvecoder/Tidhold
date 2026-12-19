using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Tidhold.Server.Data;

/// <summary>The single database of the instance: accounts and, in later lots, groups, shares and links.</summary>
internal sealed class TidholdDbContext(DbContextOptions<TidholdDbContext> options)
    : IdentityDbContext<TidholdUser, TidholdRole, Guid>(options);
