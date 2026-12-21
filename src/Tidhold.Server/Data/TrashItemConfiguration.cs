using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

/// <summary>Table of the entries in the trash.</summary>
internal sealed class TrashItemConfiguration : IEntityTypeConfiguration<TrashItem>
{
    public void Configure(EntityTypeBuilder<TrashItem> builder)
    {
        builder.Property(item => item.Path).HasMaxLength(4096);
        builder.Property(item => item.Name).HasMaxLength(1024);
        builder.Property(item => item.DeletedBy).HasMaxLength(256);

        // Stored as numbers so that SQLite can compare them in the expiry checks.
        builder.Property(item => item.DeletedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(item => new { item.OwnerId, item.DeletedAt });
        builder.HasIndex(item => item.DeletedAt);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(item => item.OwnerId).OnDelete(DeleteBehavior.Cascade);

        // The removal of a location checks for trash first. The database refuses it as a last guard.
        builder.HasOne<StorageLocation>().WithMany().HasForeignKey(item => item.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
