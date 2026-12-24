using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Runs password checks one at a time per client address and per account. Without it, parallel requests all pass the
/// address check before any failure is counted, and Identity drops the failure counts that collide on the same account,
/// so a burst of guesses would get around both lockouts.
/// </summary>
internal sealed class CredentialCheckGate(ILookupNormalizer normalizer)
{
    // Fixed number of locks shared by hashing the key: memory stays bounded whatever the number of addresses or accounts,
    // and two keys sharing a lock only wait for each other.
    private const int LockCount = 256;

    private readonly SemaphoreSlim[] _addressLocks = CreateLocks();
    private readonly SemaphoreSlim[] _accountLocks = CreateLocks();

    public async Task<IDisposable> EnterAsync(string addressKey, string accountKey, CancellationToken cancellationToken)
    {
        // Always the address lock first, then the account lock, from two separate sets: no request can wait in the other order.
        var addressLock = LockFor(_addressLocks, addressKey);
        var accountLock = LockFor(_accountLocks, AccountKey(accountKey));
        await addressLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await accountLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            addressLock.Release();
            throw;
        }

        return new Slot(addressLock, accountLock);
    }

    /// <summary>
    /// For a password check: both locks are taken within what is left of <paramref name="wait"/>, which the hash computation
    /// then spends from too. A burst of sign-ins at one account queues here, and the ones beyond the allowance are answered
    /// busy instead of waiting for every check before them (ADR 0043).
    /// </summary>
    public async Task<IDisposable> EnterAsync(string addressKey, string accountKey, PasswordCheckWait wait, CancellationToken cancellationToken)
    {
        var addressLock = LockFor(_addressLocks, addressKey);
        var accountLock = LockFor(_accountLocks, AccountKey(accountKey));
        if (!await addressLock.WaitAsync(wait.Remaining, cancellationToken).ConfigureAwait(false))
        {
            throw wait.Exceeded();
        }

        bool entered;
        try
        {
            entered = await accountLock.WaitAsync(wait.Remaining, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            addressLock.Release();
            throw;
        }

        if (!entered)
        {
            addressLock.Release();
            throw wait.Exceeded();
        }

        return new Slot(addressLock, accountLock);
    }

    /// <summary>For checks that do not name an account up front, such as a passkey sign-in.</summary>
    public async Task<IDisposable> EnterAsync(string addressKey, CancellationToken cancellationToken)
    {
        var addressLock = LockFor(_addressLocks, addressKey);
        await addressLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Slot(addressLock, accountLock: null);
    }

    // As Identity finds the account: a name typed with another case, another Unicode form or a compatibility character
    // such as the Kelvin sign opens the same account, so it must wait on the same lock.
    private string AccountKey(string userName) => normalizer.NormalizeName(userName) ?? userName;

    private static SemaphoreSlim[] CreateLocks() => Enumerable.Range(0, LockCount).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    private static SemaphoreSlim LockFor(SemaphoreSlim[] locks, string key) =>
        locks[(int)((uint)StringComparer.OrdinalIgnoreCase.GetHashCode(key) % LockCount)];

    private sealed class Slot(SemaphoreSlim addressLock, SemaphoreSlim? accountLock) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 1)
            {
                return;
            }

            accountLock?.Release();
            addressLock.Release();
        }
    }
}
