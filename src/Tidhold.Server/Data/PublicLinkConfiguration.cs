using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

internal sealed class PublicLinkConfiguration : IEntityTypeConfiguration<PublicLink>
{
    public void Configure(EntityTypeBuilder<PublicLink> builder)
    {
        builder.HasKey(link => link.Id);
        builder.Property(link => link.Path).IsRequired();
        builder.Property(link => link.TokenHash).IsRequired();

        // Stored as numbers so that SQLite can compare them in the expiry checks.
        builder.Property(link => link.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(link => link.ExpiresAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(link => link.ExpiryNoticeAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(link => link.TokenHash).IsUnique();
        builder.HasIndex(link => link.OwnerId);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(link => link.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}
