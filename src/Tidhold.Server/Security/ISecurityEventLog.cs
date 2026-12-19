namespace Tidhold.Server.Security;

/// <summary>Records events that may reveal an attack, for the administrator and for fail2ban or CrowdSec.</summary>
internal interface ISecurityEventLog
{
    /// <summary>Appends one event to the security log.</summary>
    /// <param name="securityEvent">The event to record.</param>
    /// <param name="cancellationToken">Cancels the write; callers pass a token tied to the host, not to the request.</param>
    /// <returns>A task completed once the line is written, or once the failure to write it is logged.</returns>
    ValueTask WriteAsync(SecurityEvent securityEvent, CancellationToken cancellationToken = default);
}
