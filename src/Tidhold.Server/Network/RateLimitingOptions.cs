using Tidhold.Server.Settings;

namespace Tidhold.Server.Network;

[AppliesAtOnce]
internal sealed class RateLimitingOptions
{
    public const string SectionName = "Tidhold:RateLimiting";

    /// <summary>Requests one client may send per window.</summary>
    public int PermitLimit { get; set; } = 300;

    /// <summary>
    /// Requests per window of the computers and applications that synchronise an account. Counted apart: many small files
    /// must not close the browser of the same person (ADR 0062).
    /// </summary>
    public int SyncPermitLimit { get; set; } = 3000;

    /// <summary>Length of the fixed window. Also sent to rejected clients as Retry-After.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Path prefixes never limited. Empty by default: health checks are limited like any path,
    /// since they are reachable from the Internet through the proxy.
    /// </summary>
    public string[] ExemptPaths { get; set; } = [];

    /// <summary>
    /// IPv6 clients are counted per network of this prefix length, because a home connection receives a whole /64
    /// and could otherwise rotate addresses to escape the limit.
    /// </summary>
    public int Ipv6PrefixLength { get; set; } = 64;
}
