using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Decides whether this session may add, remove or renew a second factor. Once an account has one, only a session opened
/// with two factors may change them, so the password alone, or a stolen session, cannot replace the owner's factors.
/// </summary>
internal sealed class SecondFactorChangeGuard(UserManager<TidholdUser> users, PasswordSignInService passwords)
{
    /// <summary>Returns the user, or the answer refusing the change.</summary>
    /// <param name="currentPassword">Checked like a sign-in when given, and null for changes that only need the session.</param>
    public async Task<(TidholdUser User, IResult? Refusal)> AuthorizeAsync(HttpContext context, string? currentPassword)
    {
        var user = await users.GetUserAsync(context.User).ConfigureAwait(false);
        if (user is null || user.IsDisabled || user.UserName is not { } userName)
        {
            return (new TidholdUser(), TypedResults.Unauthorized());
        }

        if (await HasSecondFactorAsync(user).ConfigureAwait(false) && !AccountClaims.HasSecondFactor(context.User))
        {
            return (user, TypedResults.Problem(
                statusCode: StatusCodes.Status403Forbidden,
                detail: "Sign in with your authenticator app or a passkey before changing them."));
        }

        if (currentPassword is null)
        {
            return (user, null);
        }

        var outcome = await passwords.CheckCurrentPasswordAsync(context, userName, currentPassword).ConfigureAwait(false);

        // Read again: the check went through Identity, which may have changed the account since.
        return (await users.GetUserAsync(context.User).ConfigureAwait(false) ?? user, CurrentPasswordCheck.Refusal(outcome));
    }

    private async Task<bool> HasSecondFactorAsync(TidholdUser user) =>
        user.TwoFactorEnabled || (await users.GetPasskeysAsync(user).ConfigureAwait(false)).Count > 0;
}
