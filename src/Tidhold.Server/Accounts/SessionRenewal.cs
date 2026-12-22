using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Issues the session cookie again after a change of second factors, keeping the "remember me" choice of the current
/// session and saying whether it now counts as two factors.
/// </summary>
internal static class SessionRenewal
{
    public static async Task SignInAgainAsync(HttpContext context, SignInManager<TidholdUser> signIn, TidholdUser user, bool secondFactorUsed)
    {
        var current = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme).ConfigureAwait(false);
        var isPersistent = current.Properties?.IsPersistent ?? false;
        if (secondFactorUsed)
        {
            await signIn.SignInWithClaimsAsync(user, isPersistent, [AccountClaims.SecondFactorUsed()]).ConfigureAwait(false);
            return;
        }

        await signIn.SignInAsync(user, isPersistent).ConfigureAwait(false);
    }

    /// <summary>
    /// Issues the current session again with the account's present security stamp, keeping its lifetime, its two-factor mark
    /// and its re-authentication time. Used when a check of the password replaced the stored hash, which renews the stamp:
    /// without it the session would end at its next validation.
    /// </summary>
    public static async Task RefreshAsync(HttpContext context, SignInManager<TidholdUser> signIn, TidholdUser user)
    {
        var current = await context.AuthenticateAsync(IdentityConstants.ApplicationScheme).ConfigureAwait(false);
        if (current.Principal is not { } principal)
        {
            return;
        }

        var kept = principal.Claims.Where(claim => claim.Type is AccountClaims.AuthenticationMethod or AccountClaims.ReauthenticatedAt);
        await signIn.SignInWithClaimsAsync(user, current.Properties, kept).ConfigureAwait(false);
    }
}
