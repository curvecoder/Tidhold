using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;

namespace Tidhold.Server.Api;

internal sealed class ApiTokenConfiguration : IEntityTypeConfiguration<ApiToken>
{
    /// <summary>Longest name the database holds. The setting <c>NameMaximumLength</c> cannot go above it.</summary>
    public const int StoredNameMaximumLength = 200;

    /// <summary>Longest list of networks the database holds. The setting <c>MaximumNetworks</c> keeps a list well below it.</summary>
    public const int StoredNetworksMaximumLength = 8000;

    public void Configure(EntityTypeBuilder<ApiToken> builder)
    {
        builder.HasKey(token => token.Id);
        builder.HasIndex(token => token.UserId);
        builder.HasIndex(token => token.PublicId).IsUnique();
        builder.Property(token => token.Name).HasMaxLength(StoredNameMaximumLength);
        builder.Property(token => token.PublicId).HasMaxLength(ApiTokenSecret.PublicIdLength);
        builder.Property(token => token.SecretHash).HasMaxLength(ApiTokenSecret.HashLength);
        builder.Property(token => token.Networks).HasMaxLength(StoredNetworksMaximumLength);
        builder.Property(token => token.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(token => token.ExpiresAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(token => token.LastUsedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
