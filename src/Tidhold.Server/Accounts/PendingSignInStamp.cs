using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Ties the cookie of a sign-in that waits for its second factor to the security stamp of the account. Identity gives that cookie
/// no stamp: whoever knew the old password could still finish with a code after the password was changed or every session ended.
/// </summary>
internal static class PendingSignInStamp
{
    private const string StampClaim = "tidhold:pending-stamp";

    /// <summary>Adds the stamp when the password step succeeds.</summary>
    public static async Task AddAsync(CookieSigningInContext context)
    {
        if (context.Principal is { Identity: ClaimsIdentity identity } && await FindStampAsync(context.HttpContext, context.Principal).ConfigureAwait(false) is { } stamp)
        {
            identity.AddClaim(new Claim(StampClaim, stamp));
        }
    }

    /// <summary>Refuses the cookie when the stamp of the account is another one since.</summary>
    public static async Task CheckAsync(CookieValidatePrincipalContext context)
    {
        // Identity keeps the state of a passkey being registered or used in the same cookie. It names no account this way, and its
        // answer is checked on its own.
        if (context.Principal is { } state && state.FindFirstValue(ClaimTypes.Name) is null)
        {
            return;
        }

        if (context.Principal is { } principal
            && await FindStampAsync(context.HttpContext, principal).ConfigureAwait(false) is { } stamp
            && string.Equals(principal.FindFirstValue(StampClaim), stamp, StringComparison.Ordinal))
        {
            return;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(IdentityConstants.TwoFactorUserIdScheme).ConfigureAwait(false);
    }

    // Identity keeps the id of the account in the name of this cookie.
    private static async Task<string?> FindStampAsync(HttpContext context, ClaimsPrincipal principal)
    {
        var users = context.RequestServices.GetRequiredService<UserManager<TidholdUser>>();
        return principal.FindFirstValue(ClaimTypes.Name) is { } id && await users.FindByIdAsync(id).ConfigureAwait(false) is { } user
            ? await users.GetSecurityStampAsync(user).ConfigureAwait(false)
            : null;
    }
}
