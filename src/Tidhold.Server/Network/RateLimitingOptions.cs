namespace Tidhold.Server.Network;

internal sealed class RateLimitingOptions
{
    public const string SectionName = "Tidhold:RateLimiting";

    /// <summary>Requests one client address may send per minute, health checks excepted.</summary>
    public int PermitsPerMinute { get; set; } = 300;
}
