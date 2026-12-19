using System.Net;
using System.Net.Sockets;

namespace Tidhold.Server.Network;

/// <summary>Key under which a client is counted: its IPv4 address, or the IPv6 network it can pick addresses from.</summary>
internal static class ClientPartition
{
    public static string KeyFor(IPAddress? address, int ipv6PrefixLength)
    {
        if (address is null || address.IsIPv4MappedToIPv6 || address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return ClientAddressFormatter.Format(address);
        }

        var bytes = address.GetAddressBytes();
        for (var bit = ipv6PrefixLength; bit < bytes.Length * 8; bit++)
        {
            bytes[bit / 8] &= (byte)~(0x80 >> (bit % 8));
        }

        return $"{new IPAddress(bytes)}/{ipv6PrefixLength}";
    }
}
