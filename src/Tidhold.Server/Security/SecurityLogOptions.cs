namespace Tidhold.Server.Security;

internal sealed class SecurityLogOptions
{
    public const string SectionName = "Tidhold:Security";

    /// <summary>File read by fail2ban or CrowdSec. Empty means <c>logs/security.log</c> under the data directory.</summary>
    public string LogFile { get; set; } = string.Empty;

    /// <summary>Longest request path kept in a log line, counted after encoding, so a client cannot fill the disk with long URLs.</summary>
    public int MaximumPathLength { get; set; } = 256;

    /// <summary>One event of a kind is written per client and per interval, because fail2ban needs a count over minutes, not every request.</summary>
    public TimeSpan EventInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Clients remembered for <see cref="EventInterval"/>. Bounds the memory an address rotation can take.</summary>
    public int TrackedClients { get; set; } = 10_000;

    /// <summary>Lines waiting to be written. Beyond it new lines are dropped and counted, so a slow disk never stalls requests.</summary>
    public int QueueCapacity { get; set; } = 1_000;
}
