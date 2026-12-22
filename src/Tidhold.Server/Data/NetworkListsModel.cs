using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

/// <summary>Tables of the block list and of the allowed networks lists.</summary>
internal static class NetworkListsModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<BlockedNetwork>(blocked =>
        {
            blocked.Property(entity => entity.Network).HasMaxLength(64);
            blocked.Property(entity => entity.Reason).HasMaxLength(256);
            blocked.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            blocked.Property(entity => entity.ExpiresAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            blocked.HasIndex(entity => entity.ExpiresAt);
        });
        builder.Entity<AllowedNetwork>(allowed =>
        {
            allowed.Property(entity => entity.Network).HasMaxLength(64);
            allowed.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            allowed.HasIndex(entity => new { entity.List, entity.Network }).IsUnique();
        });
    }
}
