namespace Tidhold.Server.Accounts;

/// <summary>Passkeys: where they are valid and how many an account may hold.</summary>
internal sealed class PasskeyOptions
{
    public const string SectionName = "Tidhold:Passkeys";

    /// <summary>Domain the passkeys are bound to; empty means the host name of each request.</summary>
    public string ServerDomain { get; init; } = string.Empty;

    /// <summary>Time the browser leaves the user to answer the authenticator; a hint the browser may ignore.</summary>
    public TimeSpan AuthenticatorTimeout { get; init; } = TimeSpan.FromMinutes(5);

    public int NameMaximumLength { get; init; } = 64;

    public int MaximumPerUser { get; init; } = 20;
}
