using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;

namespace Tidhold.Server.Calendars;

/// <summary>The tables of calendars and address books (ADR 0045).</summary>
internal static class PimConfiguration
{
    /// <summary>Longest collection name the database holds. The setting <c>NameMaximumLength</c> cannot go above it.</summary>
    public const int StoredNameMaximumLength = 200;

    /// <summary>Longest resource name, the same bound as a file name.</summary>
    public const int StoredObjectNameMaximumLength = 255;

    /// <summary>Longest <c>UID</c> kept. Clients write a UUID, sometimes with a host name.</summary>
    public const int StoredUidMaximumLength = 1024;

    /// <summary>Longest color, <c>#RRGGBBAA</c>.</summary>
    public const int StoredColorMaximumLength = 9;

    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<PimCollection>(collection =>
        {
            collection.ToTable("PimCollections");
            collection.Property(entity => entity.Name).HasMaxLength(StoredNameMaximumLength);
            collection.Property(entity => entity.Color).HasMaxLength(StoredColorMaximumLength);
            collection.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            collection.Property(entity => entity.DeletedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            collection.HasIndex(entity => entity.OwnerId);

            // The purge reads the collections whose time in the trash has passed.
            collection.HasIndex(entity => entity.DeletedAt);

            // One calendar and one address book made at first use, even when two clients ask at the same moment.
            collection.HasIndex(entity => new { entity.OwnerId, entity.Kind }).IsUnique().HasFilter("\"IsDefault\" = 1").HasDatabaseName("IX_PimCollections_OneDefault");
            collection.HasOne<TidholdUser>().WithMany().HasForeignKey(entity => entity.OwnerId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<PimObject>(item =>
        {
            item.ToTable("PimObjects");
            item.Property(entity => entity.Name).HasMaxLength(StoredObjectNameMaximumLength);
            item.Property(entity => entity.Uid).HasMaxLength(StoredUidMaximumLength);
            item.Property(entity => entity.Component).HasMaxLength(8);
            item.Property(entity => entity.ModifiedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            item.HasIndex(entity => new { entity.CollectionId, entity.Name }).IsUnique();
            item.HasIndex(entity => new { entity.CollectionId, entity.Uid }).IsUnique();
            item.HasIndex(entity => new { entity.CollectionId, entity.Revision });
            item.HasOne<PimCollection>().WithMany().HasForeignKey(entity => entity.CollectionId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<PimRemoval>(removal =>
        {
            removal.ToTable("PimRemovals");
            removal.Property(entity => entity.Name).HasMaxLength(StoredObjectNameMaximumLength);
            removal.Property(entity => entity.RemovedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            removal.HasIndex(entity => new { entity.CollectionId, entity.Revision });
            removal.HasIndex(entity => new { entity.CollectionId, entity.Name });
            removal.HasOne<PimCollection>().WithMany().HasForeignKey(entity => entity.CollectionId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<PimGrant>(grant =>
        {
            // A grant names one user or one group, never both and never neither, as on a share (ADR 0009).
            grant.ToTable("PimGrants", table => table.HasCheckConstraint("CK_PimGrants_OneGrantee", "(\"UserId\" IS NULL) <> (\"GroupId\" IS NULL)"));
            grant.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            grant.HasIndex(entity => new { entity.CollectionId, entity.UserId }).IsUnique();
            grant.HasIndex(entity => new { entity.CollectionId, entity.GroupId }).IsUnique();
            grant.HasIndex(entity => entity.UserId);
            grant.HasIndex(entity => entity.GroupId);
            grant.HasOne<PimCollection>().WithMany().HasForeignKey(entity => entity.CollectionId).OnDelete(DeleteBehavior.Cascade);
            grant.HasOne<TidholdUser>().WithMany().HasForeignKey(entity => entity.UserId).OnDelete(DeleteBehavior.Cascade);
            grant.HasOne<UserGroup>().WithMany().HasForeignKey(entity => entity.GroupId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
