namespace Tidhold.Server.Accounts;

internal enum SignInOutcomeKind
{
    SignedIn,
    SecondFactorRequired,
    Failed,
    AddressLocked,

    /// <summary>The password step of a two-step sign-in is missing or too old.</summary>
    Expired,
}

/// <summary>Result of a password sign-in. <see cref="RetryAfter"/> is set when the client address is locked.</summary>
internal sealed record SignInOutcome(SignInOutcomeKind Kind, TimeSpan? RetryAfter = null);
