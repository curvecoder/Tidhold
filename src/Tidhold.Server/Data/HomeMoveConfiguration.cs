using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

/// <summary>Table of the moves of homes between storage locations.</summary>
internal sealed class HomeMoveConfiguration : IEntityTypeConfiguration<HomeMove>
{
    public void Configure(EntityTypeBuilder<HomeMove> builder)
    {
        builder.Property(entity => entity.SourceFolder).HasMaxLength(256);
        builder.Property(entity => entity.Error).HasMaxLength(2048);
        builder.Property(entity => entity.RequestedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(entity => entity.FinishedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(entity => entity.RequestedAt);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(entity => entity.UserId).OnDelete(DeleteBehavior.Cascade);
        // Removing a location removes the history of the moves from or to it; a running move keeps it (see its removal).
        builder.HasOne<StorageLocation>().WithMany().HasForeignKey(entity => entity.SourceLocationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<StorageLocation>().WithMany().HasForeignKey(entity => entity.TargetLocationId).OnDelete(DeleteBehavior.Cascade);

        // One running move per user, even when two administrators ask at once.
        builder.HasIndex(entity => entity.UserId).IsUnique().HasFilter($"\"State\" <= {(int)HomeMove.LastActiveState}");
    }
}
