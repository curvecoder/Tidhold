using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Tests;

/// <summary>
/// The check made for a user name that is unknown or refused costs as much as a real one while accounts still hold the
/// former PBKDF2 hash, so the response time does not tell which accounts exist (ADR 0043).
/// </summary>
public sealed class DecoyPasswordHashTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task VerifyAsync_WhenEveryStoredHashIsALegacyOne_ChecksTheLegacyDecoy()
    {
        var hasher = new RecordingHasher();
        var decoy = Decoy(hasher, new StoredHashCounts(Legacy: 2, Total: 2));

        await decoy.VerifyAsync("unknown", "a password", Wait(), Token);

        hasher.Verified.Should().ContainSingle().Which.Should().NotStartWith("$", "a legacy hash is base64 text with no PHC prefix");
    }

    [Fact]
    public async Task VerifyAsync_WhenNoStoredHashIsALegacyOne_ChecksTheArgon2idDecoy()
    {
        var hasher = new RecordingHasher();
        var decoy = Decoy(hasher, new StoredHashCounts(Legacy: 0, Total: 3));

        await decoy.VerifyAsync("unknown", "a password", Wait(), Token);

        hasher.Verified.Should().ContainSingle().Which.Should().StartWith(RecordingHasher.Argon2idDecoy);
    }

    [Fact]
    public async Task VerifyAsync_WhenTheLastLegacyHashIsReplaced_StopsCheckingTheLegacyDecoy()
    {
        var hasher = new RecordingHasher();
        var census = new FixedCensus(new StoredHashCounts(Legacy: 1, Total: 1));
        var decoy = Decoy(hasher, census);

        await decoy.VerifyAsync("unknown", "a password", Wait(), Token);
        census.Counts = new StoredHashCounts(Legacy: 0, Total: 1);
        await decoy.VerifyAsync("unknown", "a password", Wait(), Token);

        hasher.Verified.Select(hash => hash.StartsWith('$')).Should().Equal(false, true);
    }

    [Fact]
    public async Task VerifyAsync_WhenHalfOfTheStoredHashesAreLegacyOnes_ChecksTheLegacyDecoyForAboutHalfOfTheNames()
    {
        var hasher = new RecordingHasher();
        var decoy = Decoy(hasher, new StoredHashCounts(Legacy: 1, Total: 2));
        var names = Enumerable.Range(0, 200).Select(index => $"user{index}").ToList();

        foreach (var name in names)
        {
            await decoy.VerifyAsync(name, "a password", Wait(), Token);
        }

        hasher.Verified.Count(hash => !hash.StartsWith('$')).Should().BeInRange(50, 150);
    }

    [Fact]
    public async Task VerifyAsync_WhenTheSameNameIsAskedAgain_ChecksTheSameKindOfHash()
    {
        var hasher = new RecordingHasher();
        var decoy = Decoy(hasher, new StoredHashCounts(Legacy: 1, Total: 2));

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await decoy.VerifyAsync("Alice", "a password", Wait(), Token);
        }

        hasher.Verified.Select(hash => hash.StartsWith('$')).Distinct().Should().ContainSingle();
    }

    [Fact]
    public async Task ReadAsync_WhenAnAccountStillHoldsALegacyHash_CountsItUntilItIsReplaced()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Passwords:LegacyHashCheckInterval"] = "00:00:00" });
        await factory.CreateUserAsync("alice");
        await factory.CreateUserAsync("bob");
        var census = factory.Services.GetRequiredService<IStoredHashCensus>();
        await StoreHashAsync(factory, "alice", new PasswordHasher<TidholdUser>().HashPassword(new TidholdUser(), AccountSeeder.Password));

        var before = await census.ReadAsync(Token);
        await StoreHashAsync(factory, "alice", PasswordHashingTests.Hasher().HashPassword(new TidholdUser(), AccountSeeder.Password));
        var after = await census.ReadAsync(Token);

        before.Should().Be(new StoredHashCounts(Legacy: 1, Total: 2));
        after.Should().Be(new StoredHashCounts(Legacy: 0, Total: 2));
    }

    [Fact]
    public async Task ReadAsync_WhenTheLastReadingIsYoungerThanTheInterval_DoesNotReadTheAccountsAgain()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Passwords:LegacyHashCheckInterval"] = "01:00:00" });
        await factory.CreateUserAsync("alice");
        var census = factory.Services.GetRequiredService<IStoredHashCensus>();
        var first = await census.ReadAsync(Token);
        await StoreHashAsync(factory, "alice", new PasswordHasher<TidholdUser>().HashPassword(new TidholdUser(), AccountSeeder.Password));

        var second = await census.ReadAsync(Token);

        second.Should().Be(first);
    }

    private static PasswordCheckWait Wait() => new(TimeProvider.System, TimeSpan.FromSeconds(30));

    private static DecoyPasswordHash Decoy(RecordingHasher hasher, StoredHashCounts counts) => Decoy(hasher, new FixedCensus(counts));

    private static DecoyPasswordHash Decoy(RecordingHasher hasher, FixedCensus census)
    {
        var storage = Options.Create(new PasswordStorageOptions());
        return new DecoyPasswordHash(hasher, Options.Create(new PasswordHasherOptions()), storage, new PasswordHashingGate(storage, TimeProvider.System), census);
    }

    private static async Task StoreHashAsync(TidholdServerFactory factory, string userName, string hash)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        await database.Users.Where(user => user.UserName == userName).ExecuteUpdateAsync(set => set.SetProperty(user => user.PasswordHash, hash), Token);
    }

    private sealed class FixedCensus(StoredHashCounts counts) : IStoredHashCensus
    {
        public StoredHashCounts Counts { get; set; } = counts;

        public Task<StoredHashCounts> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Counts);
    }

    /// <summary>Makes a recognisable Argon2id decoy and records each hash checked, without computing any Argon2id hash.</summary>
    private sealed class RecordingHasher : IPasswordHasher<TidholdUser>
    {
        public const string Argon2idDecoy = "$argon2id$v=19$decoy";

        public List<string> Verified { get; } = [];

        public string HashPassword(TidholdUser user, string password) => Argon2idDecoy;

        public PasswordVerificationResult VerifyHashedPassword(TidholdUser user, string hashedPassword, string providedPassword)
        {
            Verified.Add(hashedPassword);
            return PasswordVerificationResult.Failed;
        }
    }
}
