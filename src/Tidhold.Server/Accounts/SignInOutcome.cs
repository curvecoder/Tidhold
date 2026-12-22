namespace Tidhold.Server.Accounts;

internal enum SignInOutcomeKind
{
    SignedIn,
    SecondFactorRequired,
    Failed,
    AddressLocked,

    /// <summary>The password step of a two-step sign-in is missing or too old.</summary>
    Expired,

    /// <summary>The credentials were right, but the lockdown lets only administrators in (ADR 0040).</summary>
    Closed,
}

/// <summary>Result of a password sign-in. <see cref="RetryAfter"/> is set when the client address is locked.</summary>
internal sealed record SignInOutcome(SignInOutcomeKind Kind, TimeSpan? RetryAfter = null);
