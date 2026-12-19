namespace Tidhold.Server.Accounts;

internal enum SignInOutcomeKind
{
    SignedIn,
    SecondFactorRequired,
    Failed,
    AddressLocked,
}

/// <summary>Result of a password sign-in; <see cref="RetryAfter"/> is set when the client address is locked.</summary>
internal sealed record SignInOutcome(SignInOutcomeKind Kind, TimeSpan? RetryAfter = null);
