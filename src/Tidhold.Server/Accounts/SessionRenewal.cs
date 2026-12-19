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
}
