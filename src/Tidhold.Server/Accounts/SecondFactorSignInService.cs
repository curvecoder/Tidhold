using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>Second step of a sign-in: the code of the authenticator app or a single-use recovery code.</summary>
internal sealed class SecondFactorSignInService(
    SignInManager<TidholdUser> signIn,
    ClientFailureRecorder failures,
    CredentialCheckGate gate,
    AccountLockout lockout,
    TidholdDbContext database,
    LockdownState lockdown)
{
    public Task<SignInOutcome> AuthenticatorCodeAsync(HttpContext context, SecondFactorSignInRequest request) =>
        CheckAsync(context, () => signIn.TwoFactorAuthenticatorSignInAsync(Compact(request.Code), request.RememberMe, rememberClient: false));

    // Recovery codes are random enough that Identity does not lock the account on them. The address guard still counts failures.
    public Task<SignInOutcome> RecoveryCodeAsync(HttpContext context, RecoveryCodeSignInRequest request) =>
        CheckAsync(context, () => signIn.TwoFactorRecoveryCodeSignInAsync(request.Code.Trim()));

    private async Task<SignInOutcome> CheckAsync(HttpContext context, Func<Task<SignInResult>> check)
    {
        // No password step, or one older than the second-factor timeout: nothing to guess against, so nothing is counted.
        var user = await signIn.GetTwoFactorAuthenticationUserAsync().ConfigureAwait(false);
        if (user?.UserName is not { } userName)
        {
            return new SignInOutcome(SignInOutcomeKind.Expired);
        }

        using var slot = await gate.EnterAsync(failures.KeyOf(context), userName, context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return new SignInOutcome(SignInOutcomeKind.AddressLocked, retryAfter);
        }

        // Read again inside the gate: Identity finds the account through this request's database context, which still holds
        // the failure count from before the wait, and a stale count lets parallel guesses escape the lockout.
        await database.Entry(user).ReloadAsync(context.RequestAborted).ConfigureAwait(false);
        if (user.IsDisabled)
        {
            return failures.Fail(context, SecurityEventKind.SecondFactorFailed);
        }

        // A password step taken just before the lockdown started does not let an account that is not an administrator finish.
        if (await lockdown.IsClosedToAsync(user, context.RequestAborted).ConfigureAwait(false))
        {
            return new SignInOutcome(SignInOutcomeKind.Closed);
        }

        var result = await check().ConfigureAwait(false);
        if (result.Succeeded)
        {
            await lockout.ResetAsync(user).ConfigureAwait(false);
            return new SignInOutcome(SignInOutcomeKind.SignedIn);
        }

        await lockout.AfterFailureAsync(user, result).ConfigureAwait(false);
        return failures.Fail(context, SecurityEventKind.SecondFactorFailed);
    }

    // Apps show "123 456". People type it with or without the space.
    private static string Compact(string code) => code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
}
