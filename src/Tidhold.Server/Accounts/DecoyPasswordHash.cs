using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Spends the time of a real password check when the account does not exist or is locked, so the response time does not
/// tell an attacker which user names exist (ADR 0043). The decoy is an Argon2id hash of the current cost, made again when
/// the cost settings change. While some accounts still hold the former PBKDF2 hash, which costs several times more to
/// check, a share of the user names equal to theirs is answered with a PBKDF2 decoy instead. The choice depends on the
/// user name alone, so asking again about the same name takes the same time, as it does for a real account.
/// </summary>
internal sealed class DecoyPasswordHash(
    IPasswordHasher<TidholdUser> hasher,
    IOptions<PasswordHasherOptions> legacyOptions,
    IOptions<PasswordStorageOptions> options,
    PasswordHashingGate gate,
    IStoredHashCensus census)
{
    private readonly TidholdUser _decoyUser = new();

    // Unknown to the clients and different at each start, so the names answered with the slower decoy cannot be listed in advance.
    private readonly byte[] _choiceKey = RandomNumberGenerator.GetBytes(32);
    private readonly Lazy<string> _legacyHash = new(() => new PasswordHasher<TidholdUser>(legacyOptions).HashPassword(new TidholdUser(), Guid.NewGuid().ToString()));
    private Decoy? _decoy;

    /// <summary>The Argon2id hash the decoy checks against, which shows the algorithm and cost it spends.</summary>
    internal string Hash => Current().Hash;

    /// <summary>
    /// Checks <paramref name="password"/> against the decoy chosen for <paramref name="userName"/> within the bound on hash
    /// computations and what is left of <paramref name="wait"/>, as a real check would.
    /// </summary>
    public async Task<PasswordVerificationResult> VerifyAsync(string userName, string password, PasswordCheckWait wait, CancellationToken cancellationToken)
    {
        var counts = await census.ReadAsync(cancellationToken).ConfigureAwait(false);
        var hash = counts.Legacy > 0 && IsAnsweredLikeAFormerHash(userName, counts) ? _legacyHash.Value : Current().Hash;
        return await gate.RunAsync(() => Task.FromResult(hasher.VerifyHashedPassword(_decoyUser, hash, password)), wait, cancellationToken).ConfigureAwait(false);
    }

    private bool IsAnsweredLikeAFormerHash(string userName, StoredHashCounts counts)
    {
        var mac = HMACSHA256.HashData(_choiceKey, Encoding.UTF8.GetBytes(userName.ToUpperInvariant()));
        var fraction = BitConverter.ToUInt32(mac, 0) / (uint.MaxValue + 1.0);
        return fraction < counts.LegacyShare;
    }

    private Decoy Current()
    {
        var cost = PasswordHashCost.Of(options.Value);
        var decoy = Volatile.Read(ref _decoy);
        if (decoy is not null && decoy.Cost == cost)
        {
            return decoy;
        }

        // Two requests may both make a new decoy after a change: either one serves, and the last one written stays.
        decoy = new Decoy(cost, hasher.HashPassword(_decoyUser, Guid.NewGuid().ToString()));
        Volatile.Write(ref _decoy, decoy);
        return decoy;
    }

    private sealed record Decoy(PasswordHashCost Cost, string Hash);
}
