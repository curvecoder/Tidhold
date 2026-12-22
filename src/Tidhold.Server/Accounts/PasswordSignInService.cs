using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;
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
    LockdownState lockdown)
{
    public Task<SignInOutcome> SignInAsync(HttpContext context, SignInRequest request) =>
        CheckAsync(context, request.UserName, request.Password, user => signIn.PasswordSignInAsync(user, request.Password, request.RememberMe, lockoutOnFailure: true), completesSignIn: true);

    public Task<SignInOutcome> CheckCurrentPasswordAsync(HttpContext context, string userName, string password) =>
        CheckAsync(context, userName, password, user => signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true), completesSignIn: false);

    private async Task<SignInOutcome> CheckAsync(HttpContext context, string userName, string password, Func<TidholdUser, Task<SignInResult>> check, bool completesSignIn)
    {
        using var slot = await gate.EnterAsync(failures.KeyOf(context), userName, context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return new SignInOutcome(SignInOutcomeKind.AddressLocked, retryAfter);
        }

        // Read inside the gate, so the failure count Identity updates is the current one.
        var user = await users.FindByNameAsync(userName).ConfigureAwait(false);
        // A disabled account, or one still waiting for its invitation to be used, answers like a wrong password, with the
        // same hashing time, so the answer does not tell which accounts exist.
        if (user is null || user.IsDisabled || user.PasswordHash is null || await users.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            decoy.Verify(password);
            return failures.Fail(context, SecurityEventKind.SignInFailed);
        }

        // During a lockdown, an account that is not an administrator has its password checked, and counted, without opening a
        // session. Only a right password learns that the server is closed, so the answer tells nothing about the account.
        var closed = completesSignIn && await lockdown.IsClosedToAsync(user, context.RequestAborted).ConfigureAwait(false);
        var result = closed
            ? await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true).ConfigureAwait(false)
            : await check(user).ConfigureAwait(false);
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
}
