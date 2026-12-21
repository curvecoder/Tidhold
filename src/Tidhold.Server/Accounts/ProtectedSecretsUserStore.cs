using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>The Identity user store, with the second-factor secrets encrypted before they reach the database (ADR 0022).</summary>
internal sealed class ProtectedSecretsUserStore(TidholdDbContext context, SecondFactorSecretProtector secrets, IdentityErrorDescriber? describer = null)
    : UserStore<TidholdUser, TidholdRole, TidholdDbContext, Guid, IdentityUserClaim<Guid>, IdentityUserRole<Guid>, IdentityUserLogin<Guid>,
        IdentityUserToken<Guid>, IdentityRoleClaim<Guid>, IdentityUserPasskey<Guid>>(context, describer)
{
    public override Task SetTokenAsync(TidholdUser user, string loginProvider, string name, string? value, CancellationToken cancellationToken) =>
        base.SetTokenAsync(
            user,
            loginProvider,
            name,
            value is not null && SecondFactorSecretProtector.IsSecret(loginProvider, name) ? secrets.Protect(value) : value,
            cancellationToken);

    public override async Task<string?> GetTokenAsync(TidholdUser user, string loginProvider, string name, CancellationToken cancellationToken)
    {
        var value = await base.GetTokenAsync(user, loginProvider, name, cancellationToken).ConfigureAwait(false);
        return value is not null && SecondFactorSecretProtector.IsSecret(loginProvider, name) ? secrets.Unprotect(value) : value;
    }
}
