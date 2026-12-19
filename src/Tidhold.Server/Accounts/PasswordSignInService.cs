using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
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
    IOptions<SignInProtectionOptions> protection,
    TimeProvider timeProvider)
{
    public Task<SignInOutcome> SignInAsync(HttpContext context, SignInRequest request) =>
        CheckAsync(context, request.UserName, request.Password, user => signIn.PasswordSignInAsync(user, request.Password, request.RememberMe, lockoutOnFailure: true));

    public Task<SignInOutcome> CheckCurrentPasswordAsync(HttpContext context, string userName, string password) =>
        CheckAsync(context, userName, password, user => signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true));

    private async Task<SignInOutcome> CheckAsync(HttpContext context, string userName, string password, Func<TidholdUser, Task<SignInResult>> check)
    {
        using var slot = await gate.EnterAsync(failures.KeyOf(context), userName, context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return new SignInOutcome(SignInOutcomeKind.AddressLocked, retryAfter);
        }

        // Read inside the gate, so the failure count Identity updates is the current one.
        var user = await users.FindByNameAsync(userName).ConfigureAwait(false);
        if (user is null || await users.IsLockedOutAsync(user).ConfigureAwait(false))
        {
            decoy.Verify(password);
            return Fail(context);
        }

        var result = await check(user).ConfigureAwait(false);
        if (result.Succeeded)
        {
            await ResetLockoutsAsync(user).ConfigureAwait(false);
            return new SignInOutcome(SignInOutcomeKind.SignedIn);
        }

        // The password was right but a second factor is still due: the lockout history stays until that factor is given too.
        if (result.RequiresTwoFactor)
        {
            return new SignInOutcome(SignInOutcomeKind.SecondFactorRequired);
        }

        if (result.IsLockedOut)
        {
            await LockProgressivelyAsync(user).ConfigureAwait(false);
        }

        return Fail(context);
    }

    private SignInOutcome Fail(HttpContext context)
    {
        failures.RecordFailure(context, SecurityEventKind.SignInFailed);
        return new SignInOutcome(SignInOutcomeKind.Failed);
    }

    // Identity has just locked the account for its fixed duration; the lockout is replaced by one that doubles each time.
    private Task<IdentityResult> LockProgressivelyAsync(TidholdUser user)
    {
        var settings = protection.Value;
        user.ConsecutiveLockouts++;
        var duration = LockoutDuration.For(settings.AccountLockoutDuration, settings.MaximumLockoutDuration, user.ConsecutiveLockouts);
        return users.SetLockoutEndDateAsync(user, timeProvider.GetUtcNow() + duration);
    }

    private async Task ResetLockoutsAsync(TidholdUser user)
    {
        if (user.ConsecutiveLockouts == 0)
        {
            return;
        }

        user.ConsecutiveLockouts = 0;
        await users.UpdateAsync(user).ConfigureAwait(false);
    }
}
