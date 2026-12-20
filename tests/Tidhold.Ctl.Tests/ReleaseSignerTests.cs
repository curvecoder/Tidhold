using AwesomeAssertions;
using Tidhold.Packaging;

namespace Tidhold.Ctl.Tests;

/// <summary>The maintainer's signing key and the signature the packaging script writes (ADR 0017).</summary>
public sealed class ReleaseSignerTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidhold-signing-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string PrivateKey => Path.Combine(directory.FullName, "keys", "release-signing.pem");

    private string PublicKey => Path.Combine(directory.FullName, "release-signing.pub");

    [Fact]
    public async Task Sign_WhenGivenThePrivateKeyOfTheTrustedOne_WritesASignatureTidholdctlAccepts()
    {
        await ReleaseSigner.CreateKeysAsync(PrivateKey, PublicKey, Token);
        var archive = ReleaseArchiveWriter.Write(Path.Combine(directory.FullName, "out"), "1.0.0");
        var sums = Path.Combine(directory.FullName, "out", "SHA256SUMS.txt");

        await ReleaseSigner.SignAsync(sums, PrivateKey, PublicKey, Token);

        (await ReleaseSignature.FindProblemAsync(archive, PublicKey, Token)).Should().BeNull();
    }

    [Fact]
    public async Task CreateKeys_WhenAPrivateKeyIsAlreadyThere_KeepsItAndFails()
    {
        await ReleaseSigner.CreateKeysAsync(PrivateKey, PublicKey, Token);
        var first = await File.ReadAllTextAsync(PrivateKey, Token);

        var again = () => ReleaseSigner.CreateKeysAsync(PrivateKey, PublicKey, Token);

        await again.Should().ThrowAsync<IOException>();
        (await File.ReadAllTextAsync(PrivateKey, Token)).Should().Be(first);
    }

    [Fact]
    public async Task Sign_WhenThePrivateKeyFileIsMissing_SaysWhereItWasLookedFor()
    {
        var sums = Path.Combine(directory.FullName, "SHA256SUMS.txt");
        await File.WriteAllTextAsync(sums, "abc  x.tar.gz\n", Token);

        var sign = () => ReleaseSigner.SignAsync(sums, PrivateKey, PublicKey, Token);

        (await sign.Should().ThrowAsync<FileNotFoundException>()).WithMessage($"*{PrivateKey}*");
    }

    [Fact]
    public async Task Sign_WhenTheShippedPublicKeyIsNotThePairOfThePrivateKey_FailsAndNamesBoth()
    {
        await ReleaseSigner.CreateKeysAsync(PrivateKey, PublicKey, Token);
        var otherPublicKey = Path.Combine(directory.FullName, "other.pub");
        await ReleaseSigner.CreateKeysAsync(Path.Combine(directory.FullName, "other.pem"), otherPublicKey, Token);
        var sums = Path.Combine(directory.FullName, "SHA256SUMS.txt");
        await File.WriteAllTextAsync(sums, "abc  x.tar.gz\n", Token);

        var sign = () => ReleaseSigner.SignAsync(sums, PrivateKey, otherPublicKey, Token);

        (await sign.Should().ThrowAsync<InvalidOperationException>()).WithMessage($"*{PrivateKey}*{otherPublicKey}*");
    }

    public void Dispose() => directory.Delete(recursive: true);
}
