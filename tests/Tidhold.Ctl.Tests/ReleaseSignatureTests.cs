using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

/// <summary>An update installs only archives whose checksums the maintainer signed (ADR 0017).</summary>
public sealed class ReleaseSignatureTests : IDisposable
{
    private readonly ControlFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Sums => Path.Combine(fixture.Downloads, ReleaseChecksum.SumsFile);

    [Fact]
    public async Task Update_WhenTheChecksumsAreSignedWithTheTrustedKey_InstallsTheRelease()
    {
        var archive = fixture.Archive("1.0.0");

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeTrue(fixture.Output.ToString());
    }

    [Fact]
    public async Task Update_WhenTheSignatureIsMissing_ChangesNothing()
    {
        var archive = fixture.Archive("1.0.0");
        File.Delete(Sums + ".sig");

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("SHA256SUMS.txt.sig was not found").And.Contain("Nothing was changed");
        fixture.Layout.Current.Should().BeNull();
    }

    [Fact]
    public async Task Update_WhenTheArchiveAndItsChecksumWereReplacedAfterSigning_ChangesNothing()
    {
        var archive = fixture.Archive("1.0.0");
        var signature = await File.ReadAllTextAsync(Sums + ".sig", Token);
        File.Delete(Sums);
        ReleaseArchiveWriter.Write(fixture.Downloads, "1.0.0", ("server/forged.txt", "forged"));
        await File.WriteAllTextAsync(Sums + ".sig", signature, Token);

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("not signed by the trusted release key");
        fixture.Layout.Current.Should().BeNull();
    }

    [Fact]
    public async Task Update_WhenSignedWithAnotherKey_ChangesNothing()
    {
        var archive = fixture.Archive("1.0.0");
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await File.WriteAllTextAsync(Sums + ".sig", Convert.ToBase64String(other.SignData(await File.ReadAllBytesAsync(Sums, Token), HashAlgorithmName.SHA256)), Token);

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("not signed by the trusted release key");
    }

    [Fact]
    public async Task Update_WhenTheSignatureIsNotBase64_ChangesNothing()
    {
        var archive = fixture.Archive("1.0.0");
        await File.WriteAllTextAsync(Sums + ".sig", "not a signature", Encoding.ASCII, Token);

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("SHA256SUMS.txt.sig is not a signature");
    }

    [Fact]
    public async Task Update_WhenTheTrustedKeyFileIsMissing_NamesTheSettingAndChangesNothing()
    {
        var archive = fixture.Archive("1.0.0");
        File.Delete(fixture.Options.Value.SigningKeyFile);

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("Tidhold:Releases:SigningKeyFile").And.Contain("Nothing was changed");
    }

    [Fact]
    public async Task Update_WhenTheTrustedKeyFileHoldsNoPublicKey_NamesTheSettingAndChangesNothing()
    {
        var archive = fixture.Archive("1.0.0");
        await File.WriteAllTextAsync(fixture.Options.Value.SigningKeyFile, "garbage", Token);

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("Tidhold:Releases:SigningKeyFile").And.Contain("holds no public key");
    }

    [Fact]
    public async Task Update_WhenTheTrustedKeyFileHoldsAPrivateKey_RefusesIt()
    {
        // A private key left readable in /etc/tidhold must be noticed, not quietly used.
        var archive = fixture.Archive("1.0.0");
        await File.WriteAllTextAsync(fixture.Options.Value.SigningKeyFile, TestReleaseKey.PrivatePem, Token);

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("holds no public key");
    }

    [Fact]
    public async Task Update_WhenTheTrustedKeyIsAnotherKind_NamesTheSettingInsteadOfFailing()
    {
        var archive = fixture.Archive("1.0.0");
        using var rsa = System.Security.Cryptography.RSA.Create(2048);
        await File.WriteAllTextAsync(fixture.Options.Value.SigningKeyFile, rsa.ExportSubjectPublicKeyInfoPem(), Token);

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("Tidhold:Releases:SigningKeyFile").And.Contain("P-256");
    }

    [Fact]
    public async Task Update_WhenTheTrustedKeyHasExplicitCurveParameters_NamesTheSettingInsteadOfFailing()
    {
        var archive = fixture.Archive("1.0.0");
        using var named = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        using var spelledOut = System.Security.Cryptography.ECDsa.Create(named.ExportExplicitParameters(includePrivateParameters: false));
        await File.WriteAllTextAsync(fixture.Options.Value.SigningKeyFile, spelledOut.ExportSubjectPublicKeyInfoPem(), Token);

        (await fixture.Deployer.UpdateAsync(archive, Token)).Should().BeFalse();

        fixture.Output.ToString().Should().Contain("Tidhold:Releases:SigningKeyFile");
    }

    public void Dispose() => fixture.Dispose();
}
