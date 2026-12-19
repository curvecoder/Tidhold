using System.Net;

namespace Tidhold.Server.Blocking;

/// <summary>A network to block, read from what an administrator typed: a CIDR network or a single address.</summary>
internal static class BlockedRange
{
    /// <summary>The network, or null when the text is neither a network nor an address.</summary>
    public static IPNetwork? Parse(string text)
    {
        var trimmed = text.Trim();
        if (IPNetwork.TryParse(trimmed, out var network))
        {
            return Unmap(network);
        }

        if (!IPAddress.TryParse(trimmed, out var address))
        {
            return null;
        }

        var normalized = Normalize(address);
        return new IPNetwork(normalized, normalized.GetAddressBytes().Length * 8);
    }

    /// <summary>Whether two networks share at least one address.</summary>
    public static bool Overlaps(IPNetwork first, IPNetwork second) => first.Contains(second.BaseAddress) || second.Contains(first.BaseAddress);

    // Clients are compared in IPv4 form, so a network typed in the IPv4-mapped IPv6 form would never match. It is stored in
    // IPv4 form instead; a mapped prefix shorter than 96 bits reaches outside the mapped range and is refused.
    private static IPNetwork? Unmap(IPNetwork network)
    {
        const int MappedPrefixLength = 96;
        if (!network.BaseAddress.IsIPv4MappedToIPv6)
        {
            return network;
        }

        return network.PrefixLength < MappedPrefixLength
            ? null
            : new IPNetwork(network.BaseAddress.MapToIPv4(), network.PrefixLength - MappedPrefixLength);
    }

    /// <summary>An IPv4 client reached over IPv6 is compared as the IPv4 address it is.</summary>
    public static IPAddress Normalize(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
