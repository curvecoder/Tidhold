using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tidhold.Server.Data;

namespace Tidhold.Server.Activity;

/// <summary>The tables of the activity feed and of its digests.</summary>
internal static class ActivityModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.ApplyConfiguration(new ActivityEntryConfiguration());
        builder.ApplyConfiguration(new ActivityChannelStateConfiguration());
        builder.ApplyConfiguration(new EmailConfirmationConfiguration());
    }
}

/// <summary>Table of the activity feed.</summary>
internal sealed class ActivityEntryConfiguration : IEntityTypeConfiguration<ActivityEntry>
{
    /// <summary>Longest stored name of an actor, the same bound as the names of groups.</summary>
    private const int ActorMaximumLength = 256;

    private const int KindMaximumLength = 32;

    public void Configure(EntityTypeBuilder<ActivityEntry> builder)
    {
        builder.ToTable("ActivityEntries");
        builder.Property(entry => entry.Kind).HasConversion<string>().HasMaxLength(KindMaximumLength);
        builder.Property(entry => entry.Actor).HasMaxLength(ActorMaximumLength);
        builder.Property(entry => entry.Target).IsRequired();

        // Stored as numbers so that SQLite can compare them for the grouping window and the retention.
        builder.Property(entry => entry.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(entry => entry.ReadAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.Property(entry => entry.DeliveredAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasIndex(entry => new { entry.RecipientId, entry.Id });
        builder.HasIndex(entry => entry.DeliveredAt);
        builder.HasIndex(entry => entry.CreatedAt);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(entry => entry.RecipientId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Table of the daily counts and failures of each channel of each account.</summary>
internal sealed class ActivityChannelStateConfiguration : IEntityTypeConfiguration<ActivityChannelState>
{
    private const int ChannelMaximumLength = 16;

    public void Configure(EntityTypeBuilder<ActivityChannelState> builder)
    {
        builder.ToTable("ActivityChannelStates");
        builder.HasKey(state => new { state.UserId, state.Channel });
        builder.Property(state => state.Channel).HasMaxLength(ChannelMaximumLength);
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(state => state.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>Table of the addresses waiting for their confirmation code.</summary>
internal sealed class EmailConfirmationConfiguration : IEntityTypeConfiguration<EmailConfirmation>
{
    /// <summary>Hexadecimal SHA-256.</summary>
    private const int HashLength = 64;

    public void Configure(EntityTypeBuilder<EmailConfirmation> builder)
    {
        builder.ToTable("EmailConfirmations");
        builder.HasKey(confirmation => confirmation.UserId);
        builder.Property(confirmation => confirmation.Address).HasMaxLength(EmailAddress.MaximumLength).IsRequired();
        builder.Property(confirmation => confirmation.CodeHash).HasMaxLength(HashLength).IsRequired();
        builder.Property(confirmation => confirmation.ExpiresAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        builder.HasOne<TidholdUser>().WithMany().HasForeignKey(confirmation => confirmation.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
