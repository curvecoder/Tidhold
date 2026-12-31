using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;

namespace Tidhold.Server.Sync;

/// <summary>
/// What one computer leaves out of a folder it synchronises, for the other computers of the same account (ADR 0080). It holds
/// names of files, and nobody else reads it, even in a share.
/// </summary>
internal sealed class SyncChoices
{
    public const int MaximumComputerLength = 100;

    /// <summary>Account that wrote it. The identifier only means something with it: a client makes it.</summary>
    public Guid UserId { get; set; }

    /// <summary>The link of that computer, under a random number it chose.</summary>
    public Guid Id { get; set; }

    /// <summary>The folder it is about: a path from the home, or in a share.</summary>
    public string Place { get; set; } = string.Empty;

    /// <summary>Name of the computer, for the user.</summary>
    public string Computer { get; set; } = string.Empty;

    /// <summary>The <see cref="SyncChoicesContent"/>, as JSON.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>Whether that computer follows the changes of the others that say the same, and they its own.</summary>
    public bool IsCommon { get; set; }

    /// <summary>Last time the content became another one.</summary>
    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>Last word of the computer. It is deleted after <c>ChoicesRetentionDays</c> without any.</summary>
    public DateTimeOffset SeenAt { get; set; }
}

internal sealed class SyncChoicesConfiguration : IEntityTypeConfiguration<SyncChoices>
{
    public void Configure(EntityTypeBuilder<SyncChoices> builder)
    {
        builder.ToTable("SyncChoices");
        builder.HasKey(choices => new { choices.UserId, choices.Id });
        builder.Property(choices => choices.Id).ValueGeneratedNever();
        builder.Property(choices => choices.Place).IsRequired();
        builder.Property(choices => choices.Computer).IsRequired().HasMaxLength(SyncChoices.MaximumComputerLength);
        builder.Property(choices => choices.Content).IsRequired();
        builder.Property(choices => choices.ChangedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(choices => choices.SeenAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(choices => choices.SeenAt);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(choices => choices.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
