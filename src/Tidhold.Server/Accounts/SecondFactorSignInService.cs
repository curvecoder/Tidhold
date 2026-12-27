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
    LockdownState lockdown,
    UserManager<TidholdUser> users)
{
    public Task<SignInOutcome> AuthenticatorCodeAsync(HttpContext context, SecondFactorSignInRequest request) =>
        CheckAsync(context, () => signIn.TwoFactorAuthenticatorSignInAsync(Compact(request.Code), request.RememberMe, rememberClient: false), boundByLockout: true);

    // Identity throws on an empty code rather than refusing it: it is refused here, and counted as any wrong code.
    // Recovery codes are random enough that Identity does not lock the account on them. The address guard still counts failures.
    public Task<SignInOutcome> RecoveryCodeAsync(HttpContext context, RecoveryCodeSignInRequest request) =>
        CheckAsync(context, () => request.Code.Trim() is { Length: > 0 } code ? signIn.TwoFactorRecoveryCodeSignInAsync(code) : Task.FromResult(SignInResult.Failed), boundByLockout: false);

    private async Task<SignInOutcome> CheckAsync(HttpContext context, Func<Task<SignInResult>> check, bool boundByLockout)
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

        // An account whose second factors were removed since the password step has no second step left to finish: a recovery
        // code saved before an administrator was recovered must not open it (ADR 0036). While the account is locked, a code is
        // refused without being tried, so going on does not make the lockout longer.
        await lockout.ReadAgainAsync(user, context.RequestAborted).ConfigureAwait(false);
        if (user.IsDisabled || !user.TwoFactorEnabled || (boundByLockout && await users.IsLockedOutAsync(user).ConfigureAwait(false)))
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
