using Tidhold.Server.Settings;

namespace Tidhold.Server.Links;

/// <summary>Limits of public links (ADR 0010).</summary>
[AppliesAtOnce]
internal sealed class PublicLinksOptions
{
    public const string SectionName = "Tidhold:PublicLinks";

    /// <summary>Longest retention of expired links: ten years, the bound the other retentions of the server share.</summary>
    public static readonly TimeSpan MaximumExpiredLinkRetention = TimeSpan.FromDays(3650);

    /// <summary>Shortest time between two passes of the cleanup: a shorter one would only keep the database busy.</summary>
    public static readonly TimeSpan MinimumExpiredLinkCleanupInterval = TimeSpan.FromMinutes(1);

    /// <summary>Expiry the interface proposes for a new link. At most <see cref="MaximumLifetime"/>.</summary>
    public TimeSpan DefaultLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>Longest time a link may stay valid. The creator picks an expiry within it.</summary>
    public TimeSpan MaximumLifetime { get; init; } = TimeSpan.FromDays(90);

    /// <summary>Shortest link password accepted.</summary>
    public int PasswordMinimumLength { get; init; } = 8;

    /// <summary>Longest link password accepted.</summary>
    public int PasswordMaximumLength { get; init; } = 128;

    /// <summary>Highest download limit a link may carry.</summary>
    public int MaximumDownloadLimit { get; init; } = 100_000;

    /// <summary>Links one user may have at once, expired ones not counted.</summary>
    public int MaximumLinksPerUser { get; init; } = 500;

    /// <summary>How long a correct link password keeps the link open in the visitor's browser.</summary>
    public TimeSpan UnlockLifetime { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Value of the X-Robots-Tag header on link pages, so that search engines do not list them.</summary>
    public string RobotsTag { get; init; } = "noindex, nofollow";

    /// <summary>Wrong passwords on one link, from any addresses, before the link refuses passwords for <see cref="UnlockLockoutDuration"/>.</summary>
    public int UnlockMaxFailures { get; init; } = 10;

    /// <summary>How long a link refuses passwords after <see cref="UnlockMaxFailures"/>. Failures older than this are forgotten.</summary>
    public TimeSpan UnlockLockoutDuration { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>Links the public links page shows at most, expired ones included. Those that expire last are kept, so links that still work come first.</summary>
    public int MaximumListedLinks { get; init; } = 1000;

    /// <summary>Links whose password failures are counted at once in memory. Beyond it, new links are not counted until others go quiet.</summary>
    public int TrackedLinks { get; init; } = 10_000;

    /// <summary>Highest amount a drop link may receive in all, in megabytes. Also the amount of a drop link made without one.</summary>
    public int MaximumDropMegabytes { get; init; } = 10_240;

    /// <summary>Files a visitor may send through a drop link at once.</summary>
    public int MaximumDropFiles { get; init; } = 100;

    /// <summary>Files a drop link may receive in all, whatever their size.</summary>
    public int MaximumDropFilesPerLink { get; init; } = 1000;

    /// <summary>Sends one drop link receives at once. Visitors never use the owner's own upload slots.</summary>
    public int MaximumConcurrentDropsPerLink { get; init; } = 2;

    /// <summary>Largest password form a visitor may post, in bytes.</summary>
    public int UnlockFormMaximumBytes { get; init; } = 4096;

    /// <summary>
    /// How long an expired link stays listed on the public links page, so that its owner can extend it, before the server
    /// deletes it.
    /// </summary>
    public TimeSpan ExpiredLinkRetention { get; init; } = TimeSpan.FromDays(30);

    /// <summary>Time between two passes that delete the links expired for longer than <see cref="ExpiredLinkRetention"/>.</summary>
    [ReadAtStart]
    [WaitedFor]
    public TimeSpan ExpiredLinkCleanupInterval { get; init; } = TimeSpan.FromHours(1);

    /// <summary>Most expired links deleted in one statement, so that a long backlog never holds the database for long.</summary>
    public int ExpiredLinkCleanupBatchSize { get; init; } = 500;
}
