namespace Tidhold.Server.Passwords;

/// <summary>How many accounts hold a password hash, and how many of those hashes are still the PBKDF2 ones Identity wrote before Argon2id.</summary>
/// <param name="Legacy">Accounts whose hash is not an Argon2id one.</param>
/// <param name="Total">Accounts that hold a password hash.</param>
internal sealed record StoredHashCounts(int Legacy, int Total)
{
    /// <summary>The share of hashed accounts still on the former hash, between 0 and 1.</summary>
    public double LegacyShare => Total <= 0 ? 0 : Math.Min(1, (double)Legacy / Total);
}
