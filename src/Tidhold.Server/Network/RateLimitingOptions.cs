namespace Tidhold.Server.Network;

internal sealed class RateLimitingOptions
{
    public const string SectionName = "Tidhold:RateLimiting";

    /// <summary>Requests one client address may send per window.</summary>
    public int PermitLimit { get; set; } = 300;

    /// <summary>Length of the fixed window; also sent to rejected clients as Retry-After.</summary>
    public TimeSpan Window { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Path prefixes never limited; null means <c>/health</c>, so a supervisor polling often is never refused.</summary>
    public string[]? ExemptPaths { get; set; }
}
