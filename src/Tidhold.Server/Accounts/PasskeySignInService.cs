using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Sign-in with a passkey. The authenticator checks the user (fingerprint, face or PIN) and holds the key, so a passkey
/// counts as two factors (ADR 0006).
/// </summary>
internal sealed class PasskeySignInService(
    UserManager<TidholdUser> users,
    SignInManager<TidholdUser> signIn,
    ClientFailureRecorder failures,
    CredentialCheckGate gate,
    AccountLockout lockout)
{
    public async Task<SignInOutcome> SignInAsync(HttpContext context, PasskeySignInRequest request)
    {
        using var slot = await gate.EnterAsync(failures.KeyOf(context), context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return new SignInOutcome(SignInOutcomeKind.AddressLocked, retryAfter);
        }

        var assertion = await signIn.PerformPasskeyAssertionAsync(request.Credential).ConfigureAwait(false);
        if (!assertion.Succeeded)
        {
            return failures.Fail(context, SecurityEventKind.PasskeyFailed);
        }

        // A passkey sign-in does not go through Identity's password checks, so a disabled account is refused here.
        var user = assertion.User;
        if (user.IsDisabled)
        {
            return failures.Fail(context, SecurityEventKind.PasskeyFailed);
        }

        // The stored passkey keeps the authenticator's signature counter, which reveals a cloned authenticator.
        await users.AddOrUpdatePasskeyAsync(user, assertion.Passkey).ConfigureAwait(false);
        await lockout.LiftAsync(user).ConfigureAwait(false);
        await signIn.SignInWithClaimsAsync(user, request.RememberMe, [AccountClaims.SecondFactorUsed()]).ConfigureAwait(false);
        return new SignInOutcome(SignInOutcomeKind.SignedIn);
    }
}
