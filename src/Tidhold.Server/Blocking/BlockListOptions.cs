namespace Tidhold.Server.Blocking;

/// <summary>Bounds of the block list an administrator manages.</summary>
internal sealed class BlockListOptions
{
    public const string SectionName = "Tidhold:BlockList";

    /// <summary>Entries the list may hold; it is kept in memory and checked on every request.</summary>
    public int MaximumEntries { get; init; } = 10_000;

    /// <summary>Longest duration an administrator may give a block; a block without end needs no duration.</summary>
    public TimeSpan MaximumDuration { get; init; } = TimeSpan.FromDays(365);
}
