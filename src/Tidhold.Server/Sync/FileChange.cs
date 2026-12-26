using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;

namespace Tidhold.Server.Sync;

/// <summary>One line of the journal: something happened at a path of a home. What is there now is read when a client asks.</summary>
internal sealed class FileChange
{
    /// <summary>Grows with every line and is never used again, even when the last lines are deleted.</summary>
    public long Id { get; set; }

    public Guid OwnerId { get; set; }

    /// <summary>
    /// Random. A cursor names a line by its number and this value, so that a cursor from before a restored backup is not
    /// taken for the line that got the same number afterwards.
    /// </summary>
    public long Mark { get; set; }

    /// <summary>The path from the home, or empty for the whole home.</summary>
    public string Path { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }
}

/// <summary>The date a file had on the computer it came from, kept beside the version it came with (ADR 0059).</summary>
internal sealed class FileOrigin
{
    public long Id { get; set; }

    public Guid OwnerId { get; set; }

    public string Path { get; set; } = string.Empty;

    /// <summary>Entity tag of the version the date belongs to. Another version of the file does not have this date.</summary>
    public string Tag { get; set; } = string.Empty;

    public DateTimeOffset ModifiedAt { get; set; }
}

/// <summary>The tables of synchronisation.</summary>
internal static class SyncModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.ApplyConfiguration(new FileChangeConfiguration());
        builder.ApplyConfiguration(new FileOriginConfiguration());
        builder.ApplyConfiguration(new PartialUploadConfiguration());
    }
}

internal sealed class FileChangeConfiguration : IEntityTypeConfiguration<FileChange>
{
    public void Configure(EntityTypeBuilder<FileChange> builder)
    {
        builder.ToTable("FileChanges");
        builder.Property(change => change.Path).IsRequired();
        builder.Property(change => change.At).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(change => new { change.OwnerId, change.Id });
        builder.HasIndex(change => change.At);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(change => change.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class FileOriginConfiguration : IEntityTypeConfiguration<FileOrigin>
{
    /// <summary>Two hexadecimal numbers of 64 bits, a dash and two quotes.</summary>
    private const int TagMaximumLength = 40;

    public void Configure(EntityTypeBuilder<FileOrigin> builder)
    {
        builder.ToTable("FileOrigins");
        builder.Property(origin => origin.Path).IsRequired();
        builder.Property(origin => origin.Tag).HasMaxLength(TagMaximumLength).IsRequired();
        builder.Property(origin => origin.ModifiedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(origin => new { origin.OwnerId, origin.Path });
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(origin => origin.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}
