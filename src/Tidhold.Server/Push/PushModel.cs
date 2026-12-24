using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Tidhold.Server.Push;

/// <summary>What an account asked not to receive by Web Push. Stored as flags, so that a new account receives everything.</summary>
[Flags]
internal enum PushKinds
{
    None = 0,
    Messages = 1,
    Shares = 2,
    Drops = 4,
}

/// <summary>One browser or phone an account receives notifications on (ADR 0055).</summary>
internal sealed class PushSubscription
{
    public long Id { get; init; }

    public Guid UserId { get; set; }

    /// <summary>Address at the push service, checked by <see cref="PushEndpointPolicy"/>.</summary>
    public required string Endpoint { get; init; }

    /// <summary>The browser's P-256 public key, base64url.</summary>
    public required string PublicKey { get; set; }

    /// <summary>The browser's authentication secret, base64url.</summary>
    public required string Authentication { get; set; }

    /// <summary>Name the person sees in the list of their devices, from the browser.</summary>
    public required string DeviceName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Failed sends in a row. A success puts it back to 0.</summary>
    public int Failures { get; set; }

    /// <summary>
    /// Security stamp of the account when the device was turned on. Signing out everywhere or changing the password changes
    /// the stamp, and the device is then forgotten, so a lost phone stops showing messages.
    /// </summary>
    public required string SecurityStamp { get; set; }
}

/// <summary>The server's VAPID key pair. One row, made at the first need.</summary>
internal sealed class PushServerKey
{
    public const int SingleId = 1;

    public int Id { get; init; } = SingleId;

    /// <summary>The private key in PKCS#8, protected with Data Protection (ADR 0022).</summary>
    public required string ProtectedPrivateKey { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}

internal static class PushModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<PushSubscription>(subscription =>
        {
            subscription.Property(entity => entity.Endpoint).HasMaxLength(4096);
            subscription.Property(entity => entity.PublicKey).HasMaxLength(128);
            subscription.Property(entity => entity.Authentication).HasMaxLength(64);
            subscription.Property(entity => entity.DeviceName).HasMaxLength(256);
            subscription.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
            subscription.HasIndex(entity => entity.Endpoint).IsUnique();
            subscription.HasIndex(entity => entity.UserId);
            subscription.HasOne<Data.TidholdUser>().WithMany().HasForeignKey(entity => entity.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<PushServerKey>(key =>
        {
            key.Property(entity => entity.Id).ValueGeneratedNever();
            key.Property(entity => entity.CreatedAt).HasConversion(new DateTimeOffsetToBinaryConverter());
        });
    }
}
