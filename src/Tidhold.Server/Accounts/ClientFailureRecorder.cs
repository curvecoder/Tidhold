using Microsoft.Extensions.Options;
using Tidhold.Server.Blocking;
using Tidhold.Server.Network;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>A credential a client tried, in the one form it is compared in.</summary>
internal sealed record Credential(string Text);

/// <summary>Counts a failed credential check against the client address and writes it to the security log.</summary>
internal sealed class ClientFailureRecorder(AddressSignInGuard guard, LockoutReports lockouts, ISecurityEventLog securityLog, IOptions<RateLimitingOptions> rateLimiting)
{
    /// <summary>Time left before the client of this request may try again, or null.</summary>
    public TimeSpan? RetryAfter(HttpContext context) => guard.RetryAfter(KeyOf(context));

    /// <summary>Counts the failure of a request and logs it.</summary>
    /// <param name="context">The request.</param>
    /// <param name="kind">What failed.</param>
    /// <param name="credential">What was tried, when a program may repeat it without anyone guessing: it then counts once.</param>
    public void RecordFailure(HttpContext context, SecurityEventKind kind, Credential? credential = null)
    {
        // Not logged again either: fail2ban counts these lines, and would ban the household the guard spares. The disk would
        // also fill at the pace of the device.
        if (credential is not null && guard.HasTried(KeyOf(context), credential.Text))
        {
            return;
        }

        Count(context, credential: credential);
        Record(context, kind);
    }

    /// <summary>Counts the failure and logs it with <paramref name="loggedPath"/> in place of a request path that holds a secret.</summary>
    public void RecordFailure(HttpContext context, SecurityEventKind kind, string loggedPath)
    {
        Count(context, loggedPath);
        Log(context, kind, loggedPath);
    }

    /// <summary>Logs an event without counting it against the address.</summary>
    public void Log(HttpContext context, SecurityEventKind kind, string loggedPath) =>
        securityLog.Record(new SecurityEvent(kind, context.Connection.RemoteIpAddress, loggedPath));

    /// <summary>Records the failure and returns the outcome every failed credential check answers with.</summary>
    public SignInOutcome Fail(HttpContext context, SecurityEventKind kind)
    {
        RecordFailure(context, kind);
        return new SignInOutcome(SignInOutcomeKind.Failed);
    }

    public void RecordBlocked(HttpContext context) => Record(context, SecurityEventKind.SignInBlocked);

    // A failure that locks the address is passed on to the automatic ban, which counts the lockouts (ADR 0039).
    private void Count(HttpContext context, string? loggedPath = null, Credential? credential = null)
    {
        var key = KeyOf(context);
        if (guard.RecordFailure(key, credential?.Text))
        {
            lockouts.Report(new LockoutNotice(key, context.Connection.RemoteIpAddress, loggedPath ?? context.Request.Path.Value ?? "/"));
        }
    }

    private void Record(HttpContext context, SecurityEventKind kind) =>
        securityLog.Record(new SecurityEvent(kind, context.Connection.RemoteIpAddress, context.Request.Path.Value ?? "/"));

    // Same grouping as the rate limiter: an IPv6 client is counted per network it can pick addresses from.
    public string KeyOf(HttpContext context) => ClientPartition.KeyFor(context.Connection.RemoteIpAddress, rateLimiting.Value.Ipv6PrefixLength);
}
