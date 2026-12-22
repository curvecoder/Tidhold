using System.Net;
using Tidhold.Server.Blocking;

namespace Tidhold.Server.Access;

/// <summary>A list of allowed networks. An empty list restricts nothing (ADR 0039).</summary>
/// <param name="networks">The networks let in.</param>
/// <param name="hasUnreadableEntries">
/// True when some stored entries could not be read. The list then stays restricted to the others, even if none is left.
/// </param>
internal sealed class NetworkAllowList(IReadOnlyList<IPNetwork> networks, bool hasUnreadableEntries = false)
{
    public static readonly NetworkAllowList Everyone = new([]);

    public IReadOnlyList<IPNetwork> Networks => networks;

    public bool IsRestricted => networks.Count > 0 || hasUnreadableEntries;

    /// <summary>
    /// Whether a client may pass. An unknown address cannot be proved to be inside, so a restricted list refuses it.
    /// </summary>
    public bool Allows(IPAddress? address) => !IsRestricted || (address is not null && Contains(address));

    public bool Contains(IPAddress address)
    {
        var normalized = BlockedRange.Normalize(address);
        return networks.Any(network => network.Contains(normalized));
    }

    /// <summary>Whether a network shares at least one address with the list.</summary>
    public bool Overlaps(IPNetwork network) => networks.Any(allowed => BlockedRange.Overlaps(allowed, network));
}
