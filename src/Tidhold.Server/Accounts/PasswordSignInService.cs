using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;
using Tidhold.Server.Passwords;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Checks a password under the address guard and the progressive account lockout (ADR 0006), for a sign-in or for a password
/// change, so a stolen session cannot be used to guess the current password faster than a sign-in could.
/// </summary>
internal sealed class PasswordSignInService(
    UserManager<TidholdUser> users,
    SignInManager<TidholdUser> signIn,
    DecoyPasswordHash decoy,
    ClientFailureRecorder failures,
    CredentialCheckGate gate,
    AccountLockout lockout,
    LockdownState lockdown,
    PasswordHashingGate hashing)
{
    public Task<SignInOutcome> SignInAsync(HttpContext context, SignInRequest request) =>
        CheckAsync(context, request.UserName, request.Password, user => signIn.PasswordSignInAsync(user, request.Password, request.RememberMe, lockoutOnFailure: true), completesSignIn: true);

    public Task<SignInOutcome> CheckCurrentPasswordAsync(HttpContext context, string userName, string password) =>
        CheckAsync(context, userName, password, user => signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true), completesSignIn: false);

    private async Task<SignInOutcome> CheckAsync(HttpContext context, string userName, string password, Func<TidholdUser, Task<SignInResult>> check, bool completesSignIn)
    {
        // Started before the locks, so that a burst is answered busy instead of queueing at one account without end (ADR 0043).
        var wait = hashing.StartWait();
        using var slot = await gate.EnterAsync(failures.KeyOf(context), userName, wait, context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return new SignInOutcome(SignInOutcomeKind.AddressLocked, retryAfter);
        }

        // Read inside the gate, so the failure count Identity updates is the current one.
        var user = await FindCurrentAsync(userName, context.RequestAborted).ConfigureAwait(false);
        // A disabled account, or one still waiting for its invitation to be used, answers like a wrong password, with the
        // same hashing time, so the answer does not tell which accounts exist.
        if (user is null || user.IsDisabled || user.PasswordHash is null || await users.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            await decoy.VerifyAsync(userName, password, wait, context.RequestAborted).ConfigureAwait(false);
            return failures.Fail(context, SecurityEventKind.SignInFailed);
        }

        // During a lockdown, an account that is not an administrator has its password checked, and counted, without opening a
        // session. Only a right password learns that the server is closed, so the answer tells nothing about the account.
        var closed = completesSignIn && await lockdown.IsClosedToAsync(user, context.RequestAborted).ConfigureAwait(false);

        // Inside the address and account locks, so that parallel guesses at one account hold one hash computation at most and
        // cannot take the ones other people need to sign in. A wait that runs out throws before Identity counts anything.
        var hashBefore = user.PasswordHash;
        var result = await hashing.RunAsync(
            () => closed ? signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true) : check(user),
            wait,
            context.RequestAborted).ConfigureAwait(false);
        if (result.Succeeded && closed)
        {
            return new SignInOutcome(SignInOutcomeKind.Closed);
        }

        if (result.Succeeded)
        {
            // A current password checked before a change or a re-authentication is only the first factor: the escalating
            // lockout history stays until the caller has checked the second one too.
            if (completesSignIn)
            {
                await lockout.ResetAsync(user).ConfigureAwait(false);
            }
            else if (!string.Equals(user.PasswordHash, hashBefore, StringComparison.Ordinal))
            {
                await KeepCurrentSessionAsync(context, user).ConfigureAwait(false);
            }

            return new SignInOutcome(SignInOutcomeKind.SignedIn);
        }

        // The password was right but a second factor is still due: the lockout history stays until that factor is given too.
        if (result.RequiresTwoFactor)
        {
            return new SignInOutcome(SignInOutcomeKind.SecondFactorRequired);
        }

        await lockout.AfterFailureAsync(user, result).ConfigureAwait(false);
        return failures.Fail(context, SecurityEventKind.SignInFailed);
    }

    private async Task<TidholdUser?> FindCurrentAsync(string userName, CancellationToken cancellationToken)
    {
        var user = await users.FindByNameAsync(userName).ConfigureAwait(false);
        if (user is not null)
        {
            await lockout.ReadAgainAsync(user, cancellationToken).ConfigureAwait(false);
        }

        return user;
    }

    // A check that replaced the stored hash renewed the security stamp, which would end the session this check is made from
    // (ADR 0043). A sign-in issues its session after the check, so only the check of a password under a session needs this.
    private async Task KeepCurrentSessionAsync(HttpContext context, TidholdUser user)
    {
        if (string.Equals(users.GetUserId(context.User), user.Id.ToString(), StringComparison.Ordinal))
        {
            await SessionRenewal.RefreshAsync(context, signIn, user).ConfigureAwait(false);
        }
    }
}
