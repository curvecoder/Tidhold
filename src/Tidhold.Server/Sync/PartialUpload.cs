using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>A large file that arrives in parts. Its bytes wait beside the other uploads until it is published (ADR 0059).</summary>
internal sealed class PartialUpload
{
    /// <summary>Extension of the waiting file. Not the one of ordinary uploads, whose files are deleted at each start.</summary>
    public const string FileExtension = ".resume";

    public Guid Id { get; set; }

    public Guid OwnerId { get; set; }

    /// <summary>Location whose disk holds the waiting file: the one of the home when the upload began.</summary>
    public Guid LocationId { get; set; }

    /// <summary>Where the file goes, from the home.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Length of the whole file.</summary>
    public long Size { get; set; }

    /// <summary>
    /// Bytes that arrived, matched their digest and were pushed to the disk. The waiting file may be longer after a cut: what
    /// lies past this length is written again.
    /// </summary>
    public long Received { get; set; }

    /// <summary>Last part received. An upload left alone is deleted after <c>PendingUploadLifetime</c>.</summary>
    public DateTimeOffset UpdatedAt { get; set; }

    public string FileIn(string locationRoot) => System.IO.Path.Combine(locationRoot, FileEndpoints.UploadsFolder, $"{Id:N}{FileExtension}");
}

internal sealed class PartialUploadConfiguration : IEntityTypeConfiguration<PartialUpload>
{
    public void Configure(EntityTypeBuilder<PartialUpload> builder)
    {
        builder.ToTable("PartialUploads");
        builder.Property(upload => upload.Id).ValueGeneratedNever();
        builder.Property(upload => upload.Path).IsRequired();
        builder.Property(upload => upload.UpdatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(upload => upload.OwnerId);
        builder.HasIndex(upload => upload.UpdatedAt);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(upload => upload.OwnerId).OnDelete(DeleteBehavior.Cascade);
    }
}
