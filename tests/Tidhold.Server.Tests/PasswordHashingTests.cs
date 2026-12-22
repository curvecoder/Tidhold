using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Tests;

/// <summary>Argon2id hashes of account and link passwords, and the hashes made before them (ADR 0043).</summary>
public sealed class PasswordHashingTests
{
    private const string Password = "correct horse battery";
    private static readonly TidholdUser User = new();

    [Fact]
    public void HashPassword_WhenCalled_WritesAnArgon2idHashWithTheCostOfTheSettings()
    {
        var hash = Hasher().HashPassword(User, Password);

        hash.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public void HashPassword_WhenCalledTwiceWithTheSamePassword_UsesADifferentSalt()
    {
        var hasher = Hasher();

        hasher.HashPassword(User, Password).Should().NotBe(hasher.HashPassword(User, Password));
    }

    [Fact]
    public void VerifyHashedPassword_WhenThePasswordIsRight_ReturnsSuccess()
    {
        var hasher = Hasher();

        hasher.VerifyHashedPassword(User, hasher.HashPassword(User, Password), Password).Should().Be(PasswordVerificationResult.Success);
    }

    [Fact]
    public void VerifyHashedPassword_WhenThePasswordIsWrong_ReturnsFailed()
    {
        var hasher = Hasher();

        hasher.VerifyHashedPassword(User, hasher.HashPassword(User, Password), "correct horse batterY").Should().Be(PasswordVerificationResult.Failed);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(19, 1)]
    public void VerifyHashedPassword_WhenTheHashCostsLessThanTheSettings_ReturnsSuccessRehashNeeded(int memoryMegabytes, int iterations)
    {
        var weaker = Hasher(memoryMegabytes, iterations).HashPassword(User, Password);

        Hasher().VerifyHashedPassword(User, weaker, Password).Should().Be(PasswordVerificationResult.SuccessRehashNeeded);
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheHashCostsMoreThanTheSettings_ReturnsSuccess()
    {
        var stronger = Hasher(20, 3).HashPassword(User, Password);

        Hasher().VerifyHashedPassword(User, stronger, Password).Should().Be(PasswordVerificationResult.Success);
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheHashWasMadeByAnotherImplementation_ReturnsSuccess()
    {
        // Made by Konscious.Security.Cryptography.Argon2, which gives the reference vector of the Argon2 authors: the two
        // implementations agree on the algorithm and on the format.
        const string other = "$argon2id$v=19$m=65536,t=2,p=1$c29tZXNhbHRzb21lc2FsdA$/DO3gTkjHTS3Fia9YkXB1y76GQrWBcPYFmpyrc7fosI";

        Hasher().VerifyHashedPassword(User, other, "password").Should().Be(PasswordVerificationResult.Success);
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheHashIsALegacyIdentityHash_ReturnsSuccessRehashNeeded()
    {
        var legacy = new PasswordHasher<TidholdUser>().HashPassword(User, Password);

        Hasher().VerifyHashedPassword(User, legacy, Password).Should().Be(PasswordVerificationResult.SuccessRehashNeeded);
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheLegacyHashIsGivenAWrongPassword_ReturnsFailed()
    {
        var legacy = new PasswordHasher<TidholdUser>().HashPassword(User, Password);

        Hasher().VerifyHashedPassword(User, legacy, "wrong password here").Should().Be(PasswordVerificationResult.Failed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not base64 at all!")]
    [InlineData("$argon2id$v=19$m=x,t=2,p=1$c29tZXNhbHQ$aGFzaA")]
    [InlineData("$argon2i$v=19$m=65536,t=2,p=1$c29tZXNhbHRzb21lc2FsdA$/DO3gTkjHTS3Fia9YkXB1y76GQrWBcPYFmpyrc7fosI")]
    public void VerifyHashedPassword_WhenTheHashIsMalformed_ReturnsFailed(string hash)
    {
        Hasher().VerifyHashedPassword(User, hash, "password").Should().Be(PasswordVerificationResult.Failed);
    }

    [Theory]
    [InlineData(1_049_600, 2)]
    [InlineData(8_192, 17)]
    public void VerifyHashedPassword_WhenTheStoredCostExceedsTheCeiling_ReturnsFailedAndWarnsWithoutTheHash(int memoryKibibytes, int iterations)
    {
        var logs = new CollectingLoggerProvider();
        using var loggers = LoggerFactory.Create(builder => builder.AddProvider(logs));
        var cheap = Hasher(memoryMegabytes: 1, iterations: 2).HashPassword(User, Password);
        var tampered = cheap.Replace("m=1024,t=2", $"m={memoryKibibytes},t={iterations}", StringComparison.Ordinal);

        var account = new TidholdUser { Id = Guid.NewGuid() };

        var result = Hasher(logger: loggers.CreateLogger<Argon2idPasswordHasher<TidholdUser>>()).VerifyHashedPassword(account, tampered, Password);

        result.Should().Be(PasswordVerificationResult.Failed);
        logs.Entries.Should().ContainSingle(entry => entry.Level == LogLevel.Warning
            && entry.Message.Contains(account.Id.ToString(), StringComparison.Ordinal)
            && !entry.Message.Contains(tampered, StringComparison.Ordinal));
    }

    [Fact]
    public void VerifyHashedPassword_WhenTheStoredCostIsAtTheCeiling_ChecksThePassword()
    {
        var atCeiling = Hasher(memoryMegabytes: 1, iterations: PasswordHashCost.MaximumIterations).HashPassword(User, Password);

        Hasher().VerifyHashedPassword(User, atCeiling, Password).Should().Be(PasswordVerificationResult.SuccessRehashNeeded);
    }

    internal static Argon2idPasswordHasher<TidholdUser> Hasher(int memoryMegabytes = 19, int iterations = 2, ILogger<Argon2idPasswordHasher<TidholdUser>>? logger = null)
    {
        var options = Options.Create(new PasswordStorageOptions { HashMemoryMegabytes = memoryMegabytes, HashIterations = iterations });
        return new Argon2idPasswordHasher<TidholdUser>(options, Options.Create(new PasswordHasherOptions()), new PasswordHashingGate(options, TimeProvider.System), logger ?? NullLogger<Argon2idPasswordHasher<TidholdUser>>.Instance);
    }
}
