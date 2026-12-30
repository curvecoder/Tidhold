using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Decides whether this session may add, remove or renew a second factor, or make an app password or a token. Once an account
/// has a second factor, the password and that factor are asked for again before any of them changes (ADR 0077), so neither the
/// password nor a stolen session can replace the owner's factors.
/// </summary>
internal sealed class SecondFactorChangeGuard(UserManager<TidholdUser> users, PasswordSignInService passwords, SensitiveChangeCheck recent, AccountLockout lockout)
{
    /// <summary>Returns the user, or the answer refusing a change of their second factors.</summary>
    /// <param name="currentPassword">Checked while the account has the password alone, and null for a step that changes nothing yet.</param>
    public async Task<(TidholdUser User, IResult? Refusal)> AuthorizeFactorChangeAsync(HttpContext context, string? currentPassword)
    {
        if (await users.GetUserAsync(context.User).ConfigureAwait(false) is { IsDisabled: false } user && await HasSecondFactorAsync(user).ConfigureAwait(false))
        {
            return (user, recent.Refusal(context));
        }

        var (owner, refusal) = await AuthorizeAsync(context, currentPassword).ConfigureAwait(false);

        // Asked again: the owner may have added their first factor while the password was checked.
        return refusal is null && await HasSecondFactorAsync(owner).ConfigureAwait(false) ? (owner, recent.Refusal(context)) : (owner, refusal);
    }

    /// <summary>Returns the user, or the answer refusing a new app password or token.</summary>
    /// <param name="currentPassword">Checked like a sign-in when given, and null for changes that only need the session.</param>
    public async Task<(TidholdUser User, IResult? Refusal)> AuthorizeAsync(HttpContext context, string? currentPassword)
    {
        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null || user.IsDisabled || user.UserName is not { } userName)
        {
            return (new TidholdUser(), TypedResults.Unauthorized());
        }

        if (await SessionRefusalAsync(context, user).ConfigureAwait(false) is { } sessionRefusal)
        {
            return (user, sessionRefusal);
        }

        if (currentPassword is null)
        {
            return (user, null);
        }

        var outcome = await passwords.CheckCurrentPasswordAsync(context, userName, currentPassword).ConfigureAwait(false);

        if (CurrentPasswordCheck.Refusal(outcome) is { } refusal)
        {
            return (user, refusal);
        }

        // Read again: the check takes time, and the account may have got a second factor since.
        await lockout.ReadAgainAsync(user, context.RequestAborted).ConfigureAwait(false);
        return (user, await SessionRefusalAsync(context, user).ConfigureAwait(false));
    }

    private async Task<IResult?> SessionRefusalAsync(HttpContext context, TidholdUser user) =>
        await HasSecondFactorAsync(user).ConfigureAwait(false) && !AccountClaims.HasSecondFactor(context.User)
            ? TypedResults.Problem(statusCode: StatusCodes.Status403Forbidden, detail: "Sign in with your authenticator app or a passkey before changing them.")
            : null;

    private async Task<bool> HasSecondFactorAsync(TidholdUser user) =>
        user.TwoFactorEnabled || (await users.GetPasskeysAsync(user).ConfigureAwait(false)).Count > 0;
}
