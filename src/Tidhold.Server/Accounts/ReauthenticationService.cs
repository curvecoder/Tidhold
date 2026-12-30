using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Checks the password and second factor of the signed-in account again, as a sign-in checks them, and marks the session as
/// re-authenticated (ADR 0037). Each failure counts against the address and the account like a failed sign-in, so a stolen
/// session cannot guess the password or the code faster than the sign-in page allows.
/// </summary>
internal sealed class ReauthenticationService(
    UserManager<TidholdUser> users,
    SignInManager<TidholdUser> signIn,
    PasswordSignInService passwords,
    ClientFailureRecorder failures,
    CredentialCheckGate gate,
    AccountLockout lockout,
    TimeProvider clock)
{
    /// <summary>Options of a passkey assertion limited to the passkeys of the signed-in account.</summary>
    public async Task<IResult> PasskeyOptionsAsync(HttpContext context)
    {
        if (await users.GetUserAsync(context.User).ConfigureAwait(false) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        return TypedResults.Content(await signIn.MakePasskeyRequestOptionsAsync(user).ConfigureAwait(false), "application/json");
    }

    /// <summary>Returns the answer refusing the re-authentication, or null once the session is marked.</summary>
    /// <param name="acceptsRecoveryCode">Whether a recovery code stands in for the authenticator app, for someone who lost it.</param>
    public async Task<IResult?> ConfirmAsync(HttpContext context, ReauthenticationRequest request, bool acceptsRecoveryCode = false)
    {
        var (user, refusal) = await CheckAsync(context, request, mustHaveSecondFactor: true, acceptsRecoveryCode).ConfigureAwait(false);
        if (user is null)
        {
            return refusal ?? TypedResults.Unauthorized();
        }

        // The session is issued again with the time of this check, which proved both factors.
        var current = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme).ConfigureAwait(false);
        await signIn.SignInWithClaimsAsync(
            user,
            current.Properties?.IsPersistent ?? false,
            [AccountClaims.SecondFactorUsed(), AccountClaims.Reauthenticated(clock.GetUtcNow())]).ConfigureAwait(false);
        return null;
    }

    /// <summary>
    /// Returns the answer refusing the password, or the second factor of an account that has one, or null when both are right.
    /// It serves one action (ADR 0076) and leaves the session as it is.
    /// </summary>
    public async Task<IResult?> VerifyAsync(HttpContext context, ReauthenticationRequest request)
    {
        var (user, refusal) = await CheckAsync(context, request, mustHaveSecondFactor: false, acceptsRecoveryCode: false).ConfigureAwait(false);
        return user is null ? refusal ?? TypedResults.Unauthorized() : null;
    }

    private async Task<(TidholdUser? User, IResult? Refusal)> CheckAsync(HttpContext context, ReauthenticationRequest request, bool mustHaveSecondFactor, bool acceptsRecoveryCode)
    {
        if (await users.GetUserAsync(context.User).ConfigureAwait(false) is not { UserName: { } userName, IsDisabled: false })
        {
            return (null, TypedResults.Unauthorized());
        }

        var passwordRefusal = CurrentPasswordCheck.Refusal(await passwords.CheckCurrentPasswordAsync(context, userName, request.Password).ConfigureAwait(false));
        if (passwordRefusal is not null)
        {
            return (null, passwordRefusal);
        }

        // Read again: the password check went through Identity, which may have changed the account since.
        var user = await users.FindByNameAsync(userName).ConfigureAwait(false);
        if (user is null)
        {
            return (null, TypedResults.Unauthorized());
        }

        if (!mustHaveSecondFactor && !user.TwoFactorEnabled && (await users.GetPasskeysAsync(user).ConfigureAwait(false)).Count == 0)
        {
            return (user, null);
        }

        var secondFactorRefusal = request switch
        {
            { Credential: { Length: > 0 } credential } => await CheckPasskeyAsync(context, user, credential).ConfigureAwait(false),
            { RecoveryCode: { Length: > 0 } recoveryCode } when acceptsRecoveryCode => await CheckRecoveryCodeAsync(context, user, recoveryCode).ConfigureAwait(false),
            _ => await CheckCodeAsync(context, user, request.Code).ConfigureAwait(false),
        };
        if (secondFactorRefusal is not null)
        {
            return (null, secondFactorRefusal);
        }

        // Both factors were proved: the wrong codes typed before them no longer count towards a lockout.
        await users.ResetAccessFailedCountAsync(user).ConfigureAwait(false);
        await lockout.ResetAsync(user).ConfigureAwait(false);
        return (user, null);
    }

    private async Task<IResult?> CheckCodeAsync(HttpContext context, TidholdUser user, string? code)
    {
        if (!user.TwoFactorEnabled)
        {
            return FieldProblem(new(StringComparer.Ordinal) { ["credential"] = ["Confirm with your passkey."] });
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return FieldProblem(new(StringComparer.Ordinal) { ["code"] = ["Type the code of your authenticator app."] });
        }

        using var slot = await gate.EnterAsync(failures.KeyOf(context), user.UserName ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return Locked(context, retryAfter);
        }

        await lockout.ReadAgainAsync(user, context.RequestAborted).ConfigureAwait(false);
        var compact = code.Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal);
        var locked = await users.IsLockedOutAsync(user).ConfigureAwait(false);
        if (!locked && !user.IsDisabled && user.TwoFactorEnabled
            && await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, compact).ConfigureAwait(false))
        {
            return null;
        }

        // Counted on the account as a wrong code at sign-in is, so the account lockout bounds the guesses of a stolen session.
        // Once locked, nothing more is counted: going on would only make the lockout longer.
        if (!locked)
        {
            await users.AccessFailedAsync(user).ConfigureAwait(false);
            if (await users.IsLockedOutAsync(user).ConfigureAwait(false))
            {
                await lockout.AfterFailureAsync(user, SignInResult.LockedOut).ConfigureAwait(false);
            }
        }

        failures.RecordFailure(context, SecurityEventKind.SecondFactorFailed);
        return FieldProblem(new(StringComparer.Ordinal) { ["code"] = ["The code does not match. Check the time on the phone and try the next code."] });
    }

    // As at sign-in, a recovery code is random enough that only the address guard bounds the guesses.
    private async Task<IResult?> CheckRecoveryCodeAsync(HttpContext context, TidholdUser user, string recoveryCode)
    {
        using var slot = await gate.EnterAsync(failures.KeyOf(context), user.UserName ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return Locked(context, retryAfter);
        }

        await lockout.ReadAgainAsync(user, context.RequestAborted).ConfigureAwait(false);

        // Identity throws on an empty code rather than refusing it.
        if (!user.IsDisabled && user.TwoFactorEnabled && recoveryCode.Trim() is { Length: > 0 } code
            && (await users.RedeemTwoFactorRecoveryCodeAsync(user, code).ConfigureAwait(false)).Succeeded)
        {
            return null;
        }

        failures.RecordFailure(context, SecurityEventKind.SecondFactorFailed);
        return FieldProblem(new(StringComparer.Ordinal) { ["recoveryCode"] = ["This recovery code does not match, or was used already."] });
    }

    private async Task<IResult?> CheckPasskeyAsync(HttpContext context, TidholdUser user, string credential)
    {
        using var slot = await gate.EnterAsync(failures.KeyOf(context), user.UserName ?? string.Empty, context.RequestAborted).ConfigureAwait(false);
        if (failures.RetryAfter(context) is { } retryAfter)
        {
            failures.RecordBlocked(context);
            return Locked(context, retryAfter);
        }

        PasskeyAssertionResult<TidholdUser>? assertion;
        try
        {
            assertion = await signIn.PerformPasskeyAssertionAsync(credential).ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            // Identity throws this when no assertion was started in this browser or its state expired. For the client it is
            // a failed check like any other, and it is counted as one below.
            assertion = null;
        }

        // The options were made for this account, and a passkey of another account must not stand in for its own. The stored
        // passkey keeps the authenticator's signature counter, which reveals a cloned authenticator: without it, no success.
        await lockout.ReadAgainAsync(user, context.RequestAborted).ConfigureAwait(false);
        if (assertion is not { Succeeded: true } || assertion.User.Id != user.Id || user.IsDisabled
            || !(await users.AddOrUpdatePasskeyAsync(user, assertion.Passkey).ConfigureAwait(false)).Succeeded)
        {
            failures.RecordFailure(context, SecurityEventKind.PasskeyFailed);
            return FieldProblem(new(StringComparer.Ordinal) { ["credential"] = ["The passkey could not be verified. Try again."] });
        }

        return null;
    }

    private static IResult Locked(HttpContext context, TimeSpan retryAfter)
    {
        context.Response.Headers.RetryAfter = ((long)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, detail: "Too many failed attempts from this address.");
    }

    private static IResult FieldProblem(Dictionary<string, string[]> errors) => TypedResults.ValidationProblem(errors);
}
