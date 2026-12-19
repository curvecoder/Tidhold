using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

/// <summary>Table of the storage locations.</summary>
internal sealed class StorageLocationConfiguration : IEntityTypeConfiguration<StorageLocation>
{
    public void Configure(EntityTypeBuilder<StorageLocation> builder)
    {
        builder.HasIndex(entity => entity.Name).IsUnique();
        builder.Property(entity => entity.Name).HasMaxLength(64);
        builder.Property(entity => entity.RootPath).HasMaxLength(1024);
        builder.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
    }
}

/// <summary>Table of the user homes.</summary>
internal sealed class UserHomeConfiguration : IEntityTypeConfiguration<UserHome>
{
    public void Configure(EntityTypeBuilder<UserHome> builder)
    {
        builder.HasKey(entity => entity.UserId);
        builder.Property(entity => entity.Folder).HasMaxLength(256);
        builder.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasOne<TidholdUser>().WithOne().HasForeignKey<UserHome>(entity => entity.UserId).OnDelete(DeleteBehavior.Cascade);

        // A location that still holds homes cannot be deleted: the rows would point nowhere.
        builder.HasOne<StorageLocation>().WithMany().HasForeignKey(entity => entity.LocationId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(entity => entity.LocationId);
    }
}
