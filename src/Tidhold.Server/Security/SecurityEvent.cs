using System.Net;

namespace Tidhold.Server.Security;

/// <summary>Kind of event written to the security log; each kind is a sign of possible abuse that fail2ban may count.</summary>
internal enum SecurityEventKind
{
    RateLimitExceeded,
}

/// <summary>One line of the security log.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="ClientAddress">Address of the client as seen after the trusted proxies, or null when unknown.</param>
/// <param name="Path">Request path, as sent by the client.</param>
internal sealed record SecurityEvent(SecurityEventKind Kind, IPAddress? ClientAddress, string Path);
