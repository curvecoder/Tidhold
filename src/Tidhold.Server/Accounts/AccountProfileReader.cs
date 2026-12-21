using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>Reads the profile of the signed-in user from the database, so a removed right shows at once.</summary>
internal sealed class AccountProfileReader(UserManager<TidholdUser> users)
{
    public async Task<AccountProfile?> ReadAsync(ClaimsPrincipal principal)
    {
        var user = await users.GetUserAsync(principal).ConfigureAwait(false);
        if (user is null)
        {
            return null;
        }

        var isAdministrator = await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false);
        return new AccountProfile(user.UserName ?? string.Empty, user.DisplayName, isAdministrator, AccountClaims.HasSecondFactor(principal), user.Language);
    }
}
