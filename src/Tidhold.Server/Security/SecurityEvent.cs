using System.Net;

namespace Tidhold.Server.Security;

/// <summary>Kind of event written to the security log. Each kind is a sign of possible abuse that fail2ban may count.</summary>
internal enum SecurityEventKind
{
    RateLimitExceeded,

    /// <summary>Wrong user name or password, locked or disabled account, or wrong current password when changing it.</summary>
    SignInFailed,

    /// <summary>Sign-in attempt from an address locked after too many failures.</summary>
    SignInBlocked,

    /// <summary>Wrong code while creating the first administrator.</summary>
    SetupCodeRejected,

    /// <summary>Wrong authenticator or recovery code after a correct password.</summary>
    SecondFactorFailed,

    /// <summary>Passkey sign-in with an unknown, removed or invalid credential.</summary>
    PasskeyFailed,

    /// <summary>Invitation or password reset link with an unknown, used or expired token.</summary>
    LinkTokenRejected,

    /// <summary>Request from a network on the block list.</summary>
    AddressBlocked,

    /// <summary>
    /// Public link with an unknown, expired or revoked token. Logged but left out of the ready-made fail2ban filter: a token
    /// cannot be guessed, and any web page can make a browser request a dead link, so banning on it would let others ban visitors.
    /// </summary>
    PublicLinkNotFound,

    /// <summary>Wrong password on a public link.</summary>
    PublicLinkPasswordFailed,

    /// <summary>WebDAV request with a wrong user name or app password, or for a disabled account (ADR 0027).</summary>
    AppPasswordFailed,

    /// <summary>
    /// API request with an unknown, expired or revoked token, a token of a disabled account, or one sent from outside its
    /// networks (ADR 0041).
    /// </summary>
    ApiTokenRejected,

    /// <summary>
    /// An administrator changed a sensitive setting (ADR 0037). Logged as a record of who changed what, and left out of the
    /// fail2ban filter, since it is no sign of abuse.
    /// </summary>
    SettingChanged,

    /// <summary>
    /// An administrator, or tidholdctl, changed an allowed networks list (ADR 0039). A record of who did what, left out of the
    /// fail2ban filter.
    /// </summary>
    AllowedNetworksChanged,

    /// <summary>
    /// The server banned an address after repeated sign-in lockouts (ADR 0039). Left out of the fail2ban filter: fail2ban has
    /// already counted the failures behind it, and counting the ban too would count them twice.
    /// </summary>
    AddressBanned,

    /// <summary>
    /// The automatic bans reached Tidhold:AutoBan:MaximumEntries, and no more are added until some end (ADR 0039). Written once
    /// each time the limit is reached. Left out of the fail2ban filter: it tells the administrators, it is no sign of the
    /// client written in the line.
    /// </summary>
    AutomaticBanLimitReached,

    /// <summary>
    /// tidholdctl put the server in lockdown for a suspected compromise (ADR 0040). A record of what the operator did, left out
    /// of the fail2ban filter.
    /// </summary>
    LockdownStarted,

    /// <summary>An administrator, or tidholdctl, lifted the lockdown (ADR 0040). Left out of the fail2ban filter.</summary>
    LockdownLifted,

    /// <summary>
    /// tidholdctl reset an administrator account and issued its recovery link (ADR 0040). Left out of the fail2ban filter.
    /// </summary>
    AdministratorRecoveryRequested,

    /// <summary>
    /// Someone set a new password with a recovery link (ADR 0040). Left out of the fail2ban filter: the link was right, and a
    /// wrong one is written as link-token-rejected.
    /// </summary>
    AdministratorRecoveryUsed,
}

/// <summary>One line of the security log.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="ClientAddress">Address of the client as seen after the trusted proxies, or null when unknown.</param>
/// <param name="Path">Request path, as sent by the client.</param>
/// <param name="Fields">Further named values written after the path, in this order, such as who changed a setting.</param>
internal sealed record SecurityEvent(SecurityEventKind Kind, IPAddress? ClientAddress, string Path, IReadOnlyList<KeyValuePair<string, string>>? Fields = null);
