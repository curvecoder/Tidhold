namespace Tidhold.Server.Accounts;

/// <summary>How failed sign-ins slow down guessing, per account and per client address (ADR 0006).</summary>
internal sealed class SignInProtectionOptions
{
    public const string SectionName = "Tidhold:SignInProtection";

    /// <summary>Failed sign-ins in a row that lock an account.</summary>
    public int AccountMaxFailures { get; init; } = 5;

    /// <summary>First lockout of an account; each new lockout doubles it until a successful sign-in.</summary>
    public TimeSpan AccountLockoutDuration { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Failed sign-ins that lock a client address, whatever the accounts tried.</summary>
    public int AddressMaxFailures { get; init; } = 20;

    /// <summary>First lockout of an address; each new lockout doubles it.</summary>
    public TimeSpan AddressLockoutDuration { get; init; } = TimeSpan.FromMinutes(5);

    /// <summary>Longest lockout. An address quiet for this long starts again from the first duration.</summary>
    public TimeSpan MaximumLockoutDuration { get; init; } = TimeSpan.FromDays(1);

    /// <summary>Client addresses remembered in memory.</summary>
    public int TrackedAddresses { get; init; } = 10000;
}
