using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Sign-in with a passkey. The authenticator checks the user (fingerprint, face or PIN) and holds the key, so a passkey
/// counts as two factors (ADR 0006).
/// </summary>
internal sealed partial class PasskeySignInService(
    UserManager<TidholdUser> users,
    SignInManager<TidholdUser> signIn,
    ClientFailureRecorder failures,
    CredentialCheckGate gate,
    AccountLockout lockout,
    LockdownState lockdown,
    ILogger<PasskeySignInService> logger)
{
    public async Task<SignInOutcome> SignInAsync(HttpContext context, PasskeySignInRequest request)
    {
        using var slot = await gate.EnterAsync(failures.KeyOf(context), context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return new SignInOutcome(SignInOutcomeKind.AddressLocked, retryAfter);
        }

        PasskeyAssertionResult<TidholdUser> assertion;
        try
        {
            assertion = await signIn.PerformPasskeyAssertionAsync(request.Credential).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            // Identity throws this when no passkey sign-in was started in this browser (no options asked, or their state
            // expired), and offers no way to check first. For the client it is a failed sign-in like any other. The log keeps
            // the exception, since a server fault would look the same.
            LogAssertionError(exception);
            return failures.Fail(context, SecurityEventKind.PasskeyFailed);
        }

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

        if (await lockdown.IsClosedToAsync(user, context.RequestAborted).ConfigureAwait(false))
        {
            return new SignInOutcome(SignInOutcomeKind.Closed);
        }

        // The stored passkey keeps the authenticator's signature counter, which reveals a cloned authenticator.
        await users.AddOrUpdatePasskeyAsync(user, assertion.Passkey).ConfigureAwait(false);
        await lockout.LiftAsync(user).ConfigureAwait(false);
        await signIn.SignInWithClaimsAsync(user, request.RememberMe, [AccountClaims.SecondFactorUsed()]).ConfigureAwait(false);
        return new SignInOutcome(SignInOutcomeKind.SignedIn);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Passkey sign-in refused after an error. Usually no sign-in was started in this browser.")]
    private partial void LogAssertionError(Exception exception);
}
