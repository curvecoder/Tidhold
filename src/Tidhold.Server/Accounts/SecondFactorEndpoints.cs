using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>The authenticator app and recovery codes of the signed-in user, and a summary of their second factors.</summary>
internal static class SecondFactorEndpoints
{
    public static RouteGroupBuilder MapSecondFactorEndpoints(this RouteGroupBuilder api)
    {
        var account = api.MapGroup("/account").RequireAuthorization();
        account.MapGet("/security", GetSecurityAsync);
        account.MapPost("/authenticator/key", CreateAuthenticatorKeyAsync);
        account.MapPost("/authenticator/enable", EnableAuthenticatorAsync);
        account.MapPost("/authenticator/disable", DisableAuthenticatorAsync);
        account.MapPost("/recovery-codes", RenewRecoveryCodesAsync);
        account.MapPost("/reauthentication", ReauthenticateAsync);
        account.MapPost("/reauthentication/passkey-options", (HttpContext context, ReauthenticationService reauthentication) => reauthentication.PasskeyOptionsAsync(context));

        return api;
    }

    private static async Task<IResult> GetSecurityAsync(HttpContext context, UserManager<TidholdUser> users)
    {
        if (await users.GetUserAsync(context.User).ConfigureAwait(false) is not { } user)
        {
            return TypedResults.Unauthorized();
        }

        var passkeys = (await users.GetPasskeysAsync(user).ConfigureAwait(false))
            .Select(passkey => new PasskeySummary(PasskeyIds.Format(passkey.CredentialId), passkey.Name, passkey.CreatedAt))
            .ToList();
        var recoveryCodesLeft = await users.CountRecoveryCodesAsync(user).ConfigureAwait(false);

        return TypedResults.Ok(new AccountSecurity(user.TwoFactorEnabled, recoveryCodesLeft, passkeys));
    }

    private static async Task<IResult> ReauthenticateAsync(
        HttpContext context, ReauthenticationRequest request, AccountInputLimits limits, ReauthenticationService reauthentication)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        return await reauthentication.ConfirmAsync(context, request, acceptsRecoveryCode: true).ConfigureAwait(false) ?? TypedResults.NoContent();
    }

    private static async Task<IResult> CreateAuthenticatorKeyAsync(
        HttpContext context,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        SecondFactorChangeGuard guard,
        IOptions<AccountOptions> options)
    {
        var (user, refusal) = await guard.AuthorizeFactorChangeAsync(context, currentPassword: null).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        // Replacing the key of an active authenticator would leave the user with a phone that shows wrong codes.
        if (user.TwoFactorEnabled)
        {
            return AuthenticatorAlreadyOn();
        }

        if (!(await users.ResetAuthenticatorKeyAsync(user).ConfigureAwait(false)).Succeeded)
        {
            return ChangedMeanwhile();
        }

        // Keeps the time of the confirmation: the code of the app that follows needs it.
        await SessionRenewal.RefreshAsync(context, signIn, user).ConfigureAwait(false);
        var sharedKey = await users.GetAuthenticatorKeyAsync(user).ConfigureAwait(false) ?? string.Empty;
        var issuer = Uri.EscapeDataString(options.Value.AuthenticatorIssuer);
        var uri = $"otpauth://totp/{issuer}:{Uri.EscapeDataString(user.UserName ?? string.Empty)}?secret={sharedKey}&issuer={issuer}&digits=6";

        return TypedResults.Ok(new AuthenticatorKey(sharedKey, uri));
    }

    private static async Task<IResult> EnableAuthenticatorAsync(
        HttpContext context,
        EnableAuthenticatorRequest request,
        AccountInputLimits limits,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        SecondFactorChangeGuard guard,
        IOptions<AccountOptions> options)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        // Refused before any code is checked: the check below counts no failure, so it must not test codes of a live key.
        if (await users.GetUserAsync(context.User).ConfigureAwait(false) is { TwoFactorEnabled: true })
        {
            return AuthenticatorAlreadyOn();
        }

        // The current password is required: someone using a stolen session must not lock the owner out with their own phone.
        var (user, refusal) = await guard.AuthorizeFactorChangeAsync(context, request.CurrentPassword).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        // Asked again: another request may have turned it on while the password was checked.
        if (user.TwoFactorEnabled)
        {
            return AuthenticatorAlreadyOn();
        }

        if (await users.GetAuthenticatorKeyAsync(user).ConfigureAwait(false) is null)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "Request an authenticator key first.");
        }

        var code = request.Code.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (!await users.VerifyTwoFactorTokenAsync(user, users.Options.Tokens.AuthenticatorTokenProvider, code).ConfigureAwait(false))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["code"] = ["The code does not match. Check the time on the phone and try the next code."],
            });
        }

        // Of two requests at once, the one that comes second is refused: its codes would replace those just shown.
        if (!(await users.SetTwoFactorEnabledAsync(user, enabled: true).ConfigureAwait(false)).Succeeded
            || await users.GenerateNewTwoFactorRecoveryCodesAsync(user, options.Value.RecoveryCodeCount).ConfigureAwait(false) is not { } codes)
        {
            return ChangedMeanwhile();
        }

        // The user has just given both factors: this session counts as such, without signing in again.
        await SessionRenewal.SignInAgainAsync(context, signIn, user, secondFactorUsed: true).ConfigureAwait(false);
        return TypedResults.Ok(new RecoveryCodeList([.. codes]));
    }

    private static async Task<IResult> DisableAuthenticatorAsync(
        HttpContext context,
        CurrentPasswordRequest request,
        AccountInputLimits limits,
        UserManager<TidholdUser> users,
        SignInManager<TidholdUser> signIn,
        SecondFactorChangeGuard guard)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        var (user, refusal) = await guard.AuthorizeFactorChangeAsync(context, request.CurrentPassword).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!(await users.SetTwoFactorEnabledAsync(user, enabled: false).ConfigureAwait(false)).Succeeded
            || !(await users.ResetAuthenticatorKeyAsync(user).ConfigureAwait(false)).Succeeded
            || await users.GenerateNewTwoFactorRecoveryCodesAsync(user, number: 0).ConfigureAwait(false) is null)
        {
            return ChangedMeanwhile();
        }

        // Without any factor left, the session no longer counts as two factors. With a passkey left, its owner has just proved
        // a factor, and goes on as after removing a passkey.
        var hasPasskey = (await users.GetPasskeysAsync(user).ConfigureAwait(false)).Count > 0;
        await SessionRenewal.SignInAgainAsync(context, signIn, user, secondFactorUsed: hasPasskey).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    private static async Task<IResult> RenewRecoveryCodesAsync(
        HttpContext context,
        CurrentPasswordRequest request,
        AccountInputLimits limits,
        UserManager<TidholdUser> users,
        SecondFactorChangeGuard guard,
        IOptions<AccountOptions> options)
    {
        if (limits.Check(request) is { } tooLong)
        {
            return TypedResults.ValidationProblem(tooLong);
        }

        var (user, refusal) = await guard.AuthorizeFactorChangeAsync(context, request.CurrentPassword).ConfigureAwait(false);
        if (refusal is not null)
        {
            return refusal;
        }

        if (!user.TwoFactorEnabled)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "Recovery codes only exist while the authenticator app is on.");
        }

        return await users.GenerateNewTwoFactorRecoveryCodesAsync(user, options.Value.RecoveryCodeCount).ConfigureAwait(false) is { } codes
            ? TypedResults.Ok(new RecoveryCodeList([.. codes]))
            : ChangedMeanwhile();
    }

    private static ProblemHttpResult ChangedMeanwhile() =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "The account was changed meanwhile. Reload the page, then try again.");

    private static ProblemHttpResult AuthenticatorAlreadyOn() =>
        TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "Turn the authenticator app off before setting up a new one.");
}
