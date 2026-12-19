using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Data;

/// <summary>Table of the shares.</summary>
internal sealed class ShareConfiguration : IEntityTypeConfiguration<Share>
{
    public void Configure(EntityTypeBuilder<Share> builder)
    {
        builder.Property(entity => entity.Path).HasMaxLength(4096);
        builder.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(entity => new { entity.OwnerId, entity.Path }).IsUnique();
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(entity => entity.OwnerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(entity => entity.Grants).WithOne().HasForeignKey(grant => grant.ShareId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Table of the rights given on shares.</summary>
internal sealed class ShareGrantConfiguration : IEntityTypeConfiguration<ShareGrant>
{
    public void Configure(EntityTypeBuilder<ShareGrant> builder)
    {
        // A grant names one user or one group, never both and never neither (ADR 0009).
        builder.ToTable(table => table.HasCheckConstraint("CK_ShareGrants_OneGrantee", "(\"UserId\" IS NULL) <> (\"GroupId\" IS NULL)"));
        builder.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(entity => new { entity.ShareId, entity.UserId }).IsUnique();
        builder.HasIndex(entity => new { entity.ShareId, entity.GroupId }).IsUnique();
        builder.HasIndex(entity => entity.UserId);
        builder.HasIndex(entity => entity.GroupId);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(entity => entity.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<UserGroup>().WithMany().HasForeignKey(entity => entity.GroupId).OnDelete(DeleteBehavior.Cascade);
    }
}
