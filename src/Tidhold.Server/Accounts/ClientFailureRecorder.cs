using Microsoft.Extensions.Options;
using Tidhold.Server.Network;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>Counts a failed credential check against the client address and writes it to the security log.</summary>
internal sealed class ClientFailureRecorder(AddressSignInGuard guard, ISecurityEventLog securityLog, IOptions<RateLimitingOptions> rateLimiting)
{
    /// <summary>Time left before the client of this request may try again, or null.</summary>
    public TimeSpan? RetryAfter(HttpContext context) => guard.RetryAfter(KeyOf(context));

    public void RecordFailure(HttpContext context, SecurityEventKind kind)
    {
        guard.RecordFailure(KeyOf(context));
        Record(context, kind);
    }

    /// <summary>Records the failure and returns the outcome every failed credential check answers with.</summary>
    public SignInOutcome Fail(HttpContext context, SecurityEventKind kind)
    {
        RecordFailure(context, kind);
        return new SignInOutcome(SignInOutcomeKind.Failed);
    }

    public void RecordBlocked(HttpContext context) => Record(context, SecurityEventKind.SignInBlocked);

    private void Record(HttpContext context, SecurityEventKind kind) =>
        securityLog.Record(new SecurityEvent(kind, context.Connection.RemoteIpAddress, context.Request.Path.Value ?? "/"));

    // Same grouping as the rate limiter: an IPv6 client is counted per network it can pick addresses from.
    public string KeyOf(HttpContext context) => ClientPartition.KeyFor(context.Connection.RemoteIpAddress, rateLimiting.Value.Ipv6PrefixLength);
}
