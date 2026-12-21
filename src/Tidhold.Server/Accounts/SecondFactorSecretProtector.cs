using Microsoft.AspNetCore.DataProtection;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Encrypts the second-factor secrets Identity keeps in its token table, with the Data Protection keys kept outside the
/// database (ADR 0022): a copy of the database alone does not give away what generates the codes.
/// </summary>
internal sealed class SecondFactorSecretProtector(IDataProtectionProvider provider)
{
    /// <summary>Login provider under which Identity stores its own tokens.</summary>
    public const string IdentityProvider = "[AspNetUserStore]";

    // Marks an encrypted value, so that a value written by an earlier version is told apart and encrypted at start.
    private const string Prefix = "dp1:";

    private static readonly string[] SecretNames = ["AuthenticatorKey", "RecoveryCodes"];

    private readonly IDataProtector _protector = provider.CreateProtector("Tidhold.Accounts.SecondFactorSecrets");

    /// <summary>Names of the tokens that hold secrets.</summary>
    public static IReadOnlyList<string> Names => SecretNames;

    public static bool IsSecret(string loginProvider, string name) =>
        string.Equals(loginProvider, IdentityProvider, StringComparison.Ordinal) && SecretNames.Contains(name, StringComparer.Ordinal);

    public static bool IsProtected(string value) => value.StartsWith(Prefix, StringComparison.Ordinal);

    public string Protect(string value) => IsProtected(value) ? value : Prefix + _protector.Protect(value);

    /// <summary>The secret in clear; a value written by an earlier version, not encrypted yet, is returned as it is.</summary>
    public string Unprotect(string value) => IsProtected(value) ? _protector.Unprotect(value[Prefix.Length..]) : value;
}
