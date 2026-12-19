using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>
/// The periodic session check of Identity, which also ends the sessions of a disabled account. Checking the security stamp
/// alone is not enough: a disabled user could renew their stamp through an account action before the next check.
/// </summary>
internal sealed class AccountSessionValidator(
    IOptions<SecurityStampValidatorOptions> options,
    SignInManager<TidholdUser> signIn,
    ILoggerFactory logger) : SecurityStampValidator<TidholdUser>(options, signIn, logger)
{
    protected override async Task<TidholdUser?> VerifySecurityStamp(System.Security.Claims.ClaimsPrincipal? principal)
    {
        var user = await base.VerifySecurityStamp(principal).ConfigureAwait(false);
        return user is { IsDisabled: true } ? null : user;
    }
}
