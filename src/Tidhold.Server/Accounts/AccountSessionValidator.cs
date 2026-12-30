using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Emergency;

namespace Tidhold.Server.Accounts;

/// <summary>
/// The periodic session check of Identity, which also ends the sessions of a disabled account, or of one a lockdown keeps out. Checking the security stamp
/// alone is not enough: a disabled user could renew their stamp through an account action before the next check. A session
/// issued before the lockdown or the recovery of its account is checked at once, whatever the interval (ADR 0040).
/// </summary>
internal sealed class AccountSessionValidator(
    IOptions<SecurityStampValidatorOptions> options,
    SignInManager<TidholdUser> signIn,
    ILoggerFactory logger,
    SessionRevocations revocations,
    LockdownState lockdown,
    TidholdDbContext database) : SecurityStampValidator<TidholdUser>(options, signIn, logger)
{
    public override async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var issuedAt = context.Properties.IssuedUtc;
        if (issuedAt is { } issued
            && Guid.TryParse(SignInManager.UserManager.GetUserId(context.Principal ?? new()), out var userId)
            && await revocations.MayPredateAsync(database, userId, issued, context.HttpContext.RequestAborted).ConfigureAwait(false))
        {
            // Identity checks a session with no issue time at once. The time comes back for the renewed cookie when it passes.
            context.Properties.IssuedUtc = null;
            await base.ValidateAsync(context).ConfigureAwait(false);
            context.Properties.IssuedUtc ??= issuedAt;
            return;
        }

        await base.ValidateAsync(context).ConfigureAwait(false);
    }

    protected override async Task<TidholdUser?> VerifySecurityStamp(System.Security.Claims.ClaimsPrincipal? principal)
    {
        var user = await base.VerifySecurityStamp(principal).ConfigureAwait(false);

        // An administrator whose role was taken back during a lockdown is kept out like everyone else.
        return user is null or { IsDisabled: true } || await lockdown.IsClosedToAsync(user, CancellationToken.None).ConfigureAwait(false) ? null : user;
    }
}
