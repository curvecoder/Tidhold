using Tidhold.Server.Settings;

namespace Tidhold.Server.Blocking;

/// <summary>Bounds of the block list an administrator manages.</summary>
internal sealed class BlockListOptions
{
    /// <summary>Shortest <see cref="PurgeInterval"/>, so that the purge never turns into a busy loop.</summary>
    public static readonly TimeSpan MinimumPurgeInterval = TimeSpan.FromMinutes(1);

    public const string SectionName = "Tidhold:BlockList";

    /// <summary>Entries the list may hold. It is kept in memory and checked on every request.</summary>
    public int MaximumEntries { get; init; } = 10_000;

    /// <summary>Longest duration an administrator may give a block. A block without end needs no duration.</summary>
    public TimeSpan MaximumDuration { get; init; } = TimeSpan.FromDays(365);

    /// <summary>Time between two passes that delete the entries whose duration has passed, automatic bans included.</summary>
    [WaitedFor]
    public TimeSpan PurgeInterval { get; init; } = TimeSpan.FromHours(1);
}
