namespace Tidhold.Server.Security;

internal sealed class SecurityLogOptions
{
    public const string SectionName = "Tidhold:Security";

    /// <summary>File read by fail2ban or CrowdSec; empty means <c>logs/security.log</c> under the data directory.</summary>
    public string LogFile { get; set; } = string.Empty;
}
