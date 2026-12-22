namespace Tidhold.Server.Accounts;

/// <summary>Passwords, sessions and the first start of the instance.</summary>
internal sealed class AccountOptions
{
    public const string SectionName = "Tidhold:Accounts";

    public int PasswordMinimumLength { get; init; } = 12;

    /// <summary>Longest password accepted. Bounds the work of the password hash on a hostile request.</summary>
    public int PasswordMaximumLength { get; init; } = 1024;

    public int UserNameMaximumLength { get; init; } = 64;

    public int DisplayNameMaximumLength { get; init; } = 100;

    /// <summary>Largest body, in bytes, accepted by the account endpoints, which only receive a few short fields.</summary>
    public long RequestBodyLimit { get; init; } = 16 * 1024;

    /// <summary>How long a session lasts without activity. Each request extends it.</summary>
    public TimeSpan SessionLifetime { get; init; } = TimeSpan.FromDays(14);

    /// <summary>
    /// Bound of <see cref="SessionValidationInterval"/>, not a choice: a stolen administrator session could otherwise raise the
    /// interval and outlive "sign out everywhere" for as long as it set (ADR 0040).
    /// </summary>
    public static readonly TimeSpan MaximumSessionValidationInterval = TimeSpan.FromMinutes(5);

    /// <summary>How often a session is checked against the account, so a password change or "sign out everywhere" ends it.</summary>
    public TimeSpan SessionValidationInterval { get; init; } = TimeSpan.FromMinutes(1);

    /// <summary>Start of the cookie names. Two instances on the same host name need different prefixes.</summary>
    public string CookieNamePrefix { get; init; } = "__Host-tidhold";

    /// <summary>Name shown by authenticator apps next to the account.</summary>
    public string AuthenticatorIssuer { get; init; } = "Tidhold";

    public int RecoveryCodeCount { get; init; } = 10;

    /// <summary>Time allowed between the password and the second factor of a sign-in.</summary>
    public TimeSpan SecondFactorTimeout { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>How long the link that lets a new user choose their first password stays valid.</summary>
    public TimeSpan InvitationLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>How long a password reset link stays valid.</summary>
    public TimeSpan ResetLinkLifetime { get; init; } = TimeSpan.FromDays(1);

    /// <summary>File that receives the setup code while no account exists. Empty means <c>setup-code</c> in the data directory.</summary>
    public string SetupCodeFile { get; init; } = string.Empty;
}
