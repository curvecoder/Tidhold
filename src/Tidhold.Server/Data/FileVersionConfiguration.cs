using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

/// <summary>Table of the kept versions of files.</summary>
internal sealed class FileVersionConfiguration : IEntityTypeConfiguration<FileVersion>
{
    public void Configure(EntityTypeBuilder<FileVersion> builder)
    {
        builder.Property(version => version.Path).HasMaxLength(4096);
        builder.Property(version => version.ReplacedBy).HasMaxLength(256);

        // Stored as numbers so that SQLite can compare them in the expiry checks and the ordering.
        builder.Property(version => version.ReplacedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(version => version.ModifiedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(version => new { version.OwnerId, version.Path });
        builder.HasIndex(version => version.ReplacedAt);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(version => version.OwnerId).OnDelete(DeleteBehavior.Cascade);

        // The removal of a location checks for versions first; the database refuses it as a last guard.
        builder.HasOne<StorageLocation>().WithMany().HasForeignKey(version => version.LocationId).OnDelete(DeleteBehavior.Restrict);
    }
}
