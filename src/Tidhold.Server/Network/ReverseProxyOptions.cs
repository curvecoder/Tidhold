namespace Tidhold.Server.Network;

/// <summary>Proxies whose X-Forwarded-For and X-Forwarded-Proto headers are trusted. Headers from any other address are ignored.</summary>
internal sealed class ReverseProxyOptions
{
    public const string SectionName = "Tidhold:ReverseProxy";

    /// <summary>Addresses of the proxies, such as the one of Nginx Proxy Manager.</summary>
    public string[] KnownProxies { get; set; } = [];

    /// <summary>Networks of proxies in CIDR notation, such as <c>172.18.0.0/16</c> for a Docker network.</summary>
    public string[] KnownNetworks { get; set; } = [];

    /// <summary>Proxies in front of Tidhold, counted from the closest one, and 2 for a CDN in front of Nginx Proxy Manager.</summary>
    public int ForwardLimit { get; set; } = 1;
}
