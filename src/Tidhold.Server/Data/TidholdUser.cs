using Microsoft.AspNetCore.Identity;

namespace Tidhold.Server.Data;

/// <summary>An account of the instance.</summary>
internal sealed class TidholdUser : IdentityUser<Guid>
{
    /// <summary>Name shown to other users. The user name stays the sign-in identifier.</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>Lockouts since the last successful sign-in. Each one doubles the next lockout.</summary>
    public int ConsecutiveLockouts { get; set; }

    /// <summary>Set by an administrator: the account keeps its data but cannot sign in, and its sessions end.</summary>
    public bool IsDisabled { get; set; }

    /// <summary>Storage limit set by an administrator: null follows the default, 0 means no limit (ADR 0021).</summary>
    public long? QuotaBytes { get; set; }

    /// <summary>Requests per window set by an administrator: null follows <c>Tidhold:RateLimiting:PermitLimit</c> (ADR 0024).</summary>
    public int? RequestLimit { get; set; }

    /// <summary>Interface language chosen by the user, such as <c>fr</c>: null follows the browser (ADR 0025).</summary>
    public string? Language { get; set; }

    /// <summary>Address the user's activity digests are e-mailed to, or null to send none (ADR 0034).</summary>
    public string? NotificationEmail { get; set; }

    /// <summary>Topic on the server's ntfy server the user's activity digests are posted to, or null to post none (ADR 0034).</summary>
    public string? NtfyTopic { get; set; }

    /// <summary>Kinds of notifications the user turned off on their devices (ADR 0055). None by default.</summary>
    public Push.PushKinds MutedPushKinds { get; set; }

    /// <summary>Set by the user: the chat shows no presence for this account to anyone (ADR 0038).</summary>
    public bool HidesPresence { get; set; }

    /// <summary>
    /// When the lockdown or the recovery of the account last ended all its sessions (ADR 0040). A session issued before is
    /// checked on its next request, whatever <c>SessionValidationInterval</c> says.
    /// </summary>
    public DateTimeOffset? SessionsRevokedAt { get; set; }

    /// <summary>
    /// An account for a program, such as Home Assistant, made by an administrator (ADR 0041). It has no password, no second
    /// factor and no files, never signs in to the interface, and writes in the chat with a token an administrator gives it.
    /// </summary>
    public bool IsServiceAccount { get; set; }
}
