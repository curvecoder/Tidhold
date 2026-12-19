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
        if (!throttle.ShouldWrite(key))
        {
            return;
        }

        var line = SecurityEventFormatter.Format(securityEvent, timeProvider.GetUtcNow(), options.Value.MaximumPathLength);
        LogSecurityEvent(logger, line);
        queue.Enqueue(line);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Security event: {Line}")]
    private static partial void LogSecurityEvent(ILogger logger, string line);
}
