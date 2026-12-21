namespace Tidhold.Server.Security;

/// <summary>Records events that may reveal an attack, for the administrator and for fail2ban or CrowdSec.</summary>
internal interface ISecurityEventLog
{
    /// <summary>Queues one event without waiting for the disk. Repeated events of a client within the interval are not written again.</summary>
    /// <param name="securityEvent">The event to record.</param>
    void Record(SecurityEvent securityEvent);
}
