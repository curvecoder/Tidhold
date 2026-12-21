using Microsoft.AspNetCore.DataProtection;

namespace Tidhold.Server.Settings;

/// <summary>Encrypts secret settings (passwords, tokens) before they reach the database (ADR 0022, ADR 0024).</summary>
internal sealed class SettingSecretProtector(IDataProtectionProvider provider)
{
    private const string Prefix = "dp1:";

    private readonly IDataProtector _protector = provider.CreateProtector("Tidhold.Settings.Secrets");

    public string Protect(string value) => Prefix + _protector.Protect(value);

    public string Unprotect(string value) => value.StartsWith(Prefix, StringComparison.Ordinal) ? _protector.Unprotect(value[Prefix.Length..]) : value;
}
