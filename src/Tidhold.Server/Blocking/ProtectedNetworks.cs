using System.Net;
using Microsoft.Extensions.Options;
using Tidhold.Server.Network;

namespace Tidhold.Server.Blocking;

/// <summary>
/// Networks the block list must never hold. Blocking the proxy or the loopback would refuse every request that reaches the
/// server without a forwarded address, the health probes included.
/// </summary>
internal sealed class ProtectedNetworks(IOptions<ReverseProxyOptions> reverseProxy)
{
    /// <summary>What a network to block would include that must stay open, or null when it includes none of it.</summary>
    public string? ProtectedPartOf(IPNetwork network)
    {
        if (network.Contains(IPAddress.Loopback) || network.Contains(IPAddress.IPv6Loopback))
        {
            return "the loopback address";
        }

        var proxies = reverseProxy.Value.KnownProxies.Select(BlockedRange.Parse).Concat(reverseProxy.Value.KnownNetworks.Select(BlockedRange.Parse));
        return proxies.Any(proxy => proxy is { } known && BlockedRange.Overlaps(network, known)) ? "a declared proxy" : null;
    }
}
