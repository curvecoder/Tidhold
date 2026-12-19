using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Spends the time of a real password check when the account does not exist or is locked, so the response time does not
/// tell an attacker which user names exist.
/// </summary>
internal sealed class DecoyPasswordHash
{
    private readonly PasswordHasher<TidholdUser> _hasher;
    private readonly TidholdUser _decoyUser = new();
    private readonly string _hash;

    // Same hashing settings as Identity's own hasher, so the decoy check costs the same time as a real one.
    public DecoyPasswordHash(IOptions<PasswordHasherOptions> options)
    {
        _hasher = new PasswordHasher<TidholdUser>(options);
        _hash = _hasher.HashPassword(_decoyUser, Guid.NewGuid().ToString());
    }

    public void Verify(string password) => _hasher.VerifyHashedPassword(_decoyUser, _hash, password);
}
