using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>The progressive lockout of an account (ADR 0006): each new lockout lasts twice as long as the previous one.</summary>
internal sealed class AccountLockout(UserManager<TidholdUser> users, TidholdDbContext database, IOptions<SignInProtectionOptions> protection, TimeProvider timeProvider)
{
    /// <summary>
    /// Reads the account from the database again. Call it once the account's turn has come: Identity finds the account through
    /// this request's database context, which still holds the failure count from before the wait, and a stale count lets
    /// parallel guesses escape the lockout.
    /// </summary>
    public Task ReadAgainAsync(TidholdUser user, CancellationToken cancellationToken) => database.Entry(user).ReloadAsync(cancellationToken);

    /// <summary>Replaces the fixed lockout Identity has just set by one that doubles each time.</summary>
    public async Task AfterFailureAsync(TidholdUser user, SignInResult result)
    {
        if (!result.IsLockedOut)
        {
            return;
        }

        var settings = protection.Value;
        user.ConsecutiveLockouts++;
        var duration = LockoutDuration.For(settings.AccountLockoutDuration, settings.MaximumLockoutDuration, user.ConsecutiveLockouts);
        await users.SetLockoutEndDateAsync(user, timeProvider.GetUtcNow() + duration).ConfigureAwait(false);
    }

    public async Task ResetAsync(TidholdUser user)
    {
        if (user.ConsecutiveLockouts == 0)
        {
            return;
        }

        user.ConsecutiveLockouts = 0;
        await users.UpdateAsync(user).ConfigureAwait(false);
    }

    /// <summary>
    /// Ends a lockout once the owner has proved who they are with a passkey: lockouts come from password guesses, so they
    /// must not keep out the one person who does not need the password.
    /// </summary>
    public async Task LiftAsync(TidholdUser user)
    {
        user.ConsecutiveLockouts = 0;
        await users.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
        await users.SetLockoutEndDateAsync(user, lockoutEnd: null).ConfigureAwait(false);
    }
}
