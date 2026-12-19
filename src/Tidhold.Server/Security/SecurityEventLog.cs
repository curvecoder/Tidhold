using Microsoft.Extensions.Options;
using Tidhold.Server.Network;

namespace Tidhold.Server.Security;

internal sealed partial class SecurityEventLog(
    IOptions<SecurityLogOptions> options,
    SecurityEventThrottle throttle,
    SecurityLogQueue queue,
    TimeProvider timeProvider,
    ILogger<SecurityEventLog> logger) : ISecurityEventLog
{
    public void Record(SecurityEvent securityEvent)
    {
        ArgumentNullException.ThrowIfNull(securityEvent);

        var key = $"{SecurityEventFormatter.FormatKind(securityEvent.Kind)} {ClientAddressFormatter.Format(securityEvent.ClientAddress)}";
        if (IsThrottled(securityEvent.Kind) && !throttle.ShouldWrite(key))
        {
            return;
        }

        var line = SecurityEventFormatter.Format(securityEvent, timeProvider.GetUtcNow(), options.Value.MaximumPathLength);
        LogSecurityEvent(logger, line);
        queue.Enqueue(line);
    }

    // Kinds a client can repeat at request speed are throttled to protect the disk. Failed sign-ins are not: the address guard
    // already bounds them, and fail2ban must count each one to ban within its find time.
    private static bool IsThrottled(SecurityEventKind kind) => kind is SecurityEventKind.RateLimitExceeded or SecurityEventKind.SignInBlocked or SecurityEventKind.AddressBlocked;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Security event: {Line}")]
    private static partial void LogSecurityEvent(ILogger logger, string line);
}
