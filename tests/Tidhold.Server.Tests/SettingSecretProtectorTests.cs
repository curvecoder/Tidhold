using AwesomeAssertions;
using Microsoft.AspNetCore.DataProtection;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Tests;

/// <summary>Secret settings are stored encrypted (ADR 0024).</summary>
public sealed class SettingSecretProtectorTests
{
    private readonly SettingSecretProtector _protector = new(new EphemeralDataProtectionProvider());

    [Fact]
    public void Protect_WhenGivenAToken_StoresNeitherTheTokenNorAnythingReadableAndReadsItBack()
    {
        const string token = "tk_secret-value-123";

        var stored = _protector.Protect(token);

        stored.Should().StartWith("dp1:").And.NotContain(token);
        _protector.Unprotect(stored).Should().Be(token);
    }

    [Fact]
    public void Unprotect_WhenTheValueWasNotEncrypted_ReturnsItUnchanged()
    {
        _protector.Unprotect("plain").Should().Be("plain");
    }
}
