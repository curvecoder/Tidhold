using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;

namespace Tidhold.Server.Sync;

/// <summary>
/// The linked folders and the settings of one computer, to find them again once it is installed anew (ADR 0082). It holds
/// paths of that computer, and only its account reads it.
/// </summary>
internal sealed class SyncComputer
{
    public const int MaximumNameLength = 100;

    /// <summary>Account that wrote it. The identifier only means something with it: a client makes it.</summary>
    public Guid UserId { get; set; }

    /// <summary>The computer, under a random number it chose.</summary>
    public Guid Id { get; set; }

    /// <summary>Name of the computer, for the user.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>A JSON object only the client reads: the server must not know each of its settings.</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>Last time the content became another one.</summary>
    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>Last word of the computer. It is deleted after <c>ChoicesRetentionDays</c> without any.</summary>
    public DateTimeOffset SeenAt { get; set; }
}

internal sealed class SyncComputerConfiguration : IEntityTypeConfiguration<SyncComputer>
{
    public void Configure(EntityTypeBuilder<SyncComputer> builder)
    {
        builder.ToTable("SyncComputers");
        builder.HasKey(computer => new { computer.UserId, computer.Id });
        builder.Property(computer => computer.Id).ValueGeneratedNever();
        builder.Property(computer => computer.Name).IsRequired().HasMaxLength(SyncComputer.MaximumNameLength);
        builder.Property(computer => computer.Content).IsRequired();
        builder.Property(computer => computer.ChangedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(computer => computer.SeenAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(computer => computer.SeenAt);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(computer => computer.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
