using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;

namespace Tidhold.Server.Dav;

internal sealed class AppPasswordConfiguration : IEntityTypeConfiguration<AppPassword>
{
    /// <summary>Longest name the database holds. The setting <c>NameMaximumLength</c> cannot go above it.</summary>
    public const int StoredNameMaximumLength = 200;

    /// <summary>Longest folder path the database holds, the same as for the path of a share.</summary>
    public const int StoredFolderMaximumLength = 4096;

    public void Configure(EntityTypeBuilder<AppPassword> builder)
    {
        builder.HasKey(password => password.Id);
        builder.HasIndex(password => password.UserId);
        builder.Property(password => password.Name).HasMaxLength(StoredNameMaximumLength);
        builder.Property(password => password.SecretHash).HasMaxLength(AppPasswordSecret.HashLength);
        builder.Property(password => password.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(password => password.LastUsedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(password => password.Folder).HasMaxLength(StoredFolderMaximumLength);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(password => password.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
