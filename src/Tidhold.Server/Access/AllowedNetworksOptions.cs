using Tidhold.Server.Settings;

namespace Tidhold.Server.Access;

/// <summary>Bounds of the allowed networks lists an administrator sets, and how tidholdctl empties them (ADR 0039).</summary>
[AppliesAtOnce]
internal sealed class AllowedNetworksOptions
{
    public const string SectionName = "Tidhold:AllowedNetworks";

    /// <summary>Networks one list may hold. Both lists are kept in memory and checked on every request.</summary>
    public int MaximumEntries { get; init; } = 100;

    /// <summary>
    /// File that <c>tidholdctl allowed-networks clear</c> writes and the server reads at start, then deletes. A relative path
    /// is inside the data directory.
    /// </summary>
    [ReadAtStart]
    public string ClearRequestFile { get; init; } = "clear-allowed-networks";
}
