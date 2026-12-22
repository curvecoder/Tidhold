using Tidhold.Server.Settings;

namespace Tidhold.Server.Blocking;

/// <summary>When an address locked out again and again goes to the block list on its own (ADR 0039).</summary>
[AppliesAtOnce]
internal sealed class AutoBanOptions
{
    public const string SectionName = "Tidhold:AutoBan";

    /// <summary>Whether repeated address lockouts lead to a ban.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Address lockouts within <see cref="Window"/> that ban the address.</summary>
    public int LockoutsBeforeBan { get; init; } = 3;

    /// <summary>Time within which the lockouts must happen.</summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromHours(24);

    /// <summary>How long a ban lasts. An administrator may lift it sooner.</summary>
    public TimeSpan Duration { get; init; } = TimeSpan.FromDays(30);

    /// <summary>Addresses whose lockouts are remembered in memory. The one locked out longest ago makes room for a new one.</summary>
    public int TrackedAddresses { get; init; } = 10_000;

    /// <summary>
    /// Automatic bans the block list may hold at once, strictly below Tidhold:BlockList:MaximumEntries, so that a client with
    /// many addresses cannot fill the list and leave no room for the administrators.
    /// </summary>
    public int MaximumEntries { get; init; } = 2_000;

    /// <summary>Lockouts waiting to be counted. Beyond it a lockout is not counted, and the address stays locked out as before.</summary>
    [ReadAtStart]
    public int QueueCapacity { get; init; } = 1_000;
}
