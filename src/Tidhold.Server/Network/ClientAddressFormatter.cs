using System.Net;

namespace Tidhold.Server.Network;

/// <summary>One text per client, so rate limits and fail2ban bans apply whether the socket reports IPv4 or IPv4-mapped IPv6.</summary>
internal static class ClientAddressFormatter
{
    public const string Unknown = "-";

    public static string Format(IPAddress? address)
    {
        if (address is null)
        {
            return Unknown;
        }

        return address.IsIPv4MappedToIPv6 ? address.MapToIPv4().ToString() : address.ToString();
    }
}
