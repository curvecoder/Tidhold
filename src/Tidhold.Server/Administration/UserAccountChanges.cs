using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Administration;

/// <summary>
/// Changes an administrator makes to another account. Changes that could lock the administrator out of their own account
/// (disable, revoke, second factor reset) are refused on themself; the account screen covers their own second factors.
/// </summary>
internal sealed class UserAccountChanges(UserManager<TidholdUser> users, AccountLinkService links)
{
    public Task<IResult> DisableAsync(HttpContext context, Guid id) =>
        ApplyAsync(context, id, refuseOnSelf: true, async user =>
        {
            user.IsDisabled = true;
            await users.UpdateAsync(user).ConfigureAwait(false);

            // Links handed out before stay dead: enabling the account again must not revive a link given to the wrong person.
            await links.RevokeAllAsync(user.Id, context.RequestAborted).ConfigureAwait(false);

            // A new security stamp ends the account's sessions at their next check.
            return await users.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        });

    public Task<IResult> EnableAsync(HttpContext context, Guid id) =>
        ApplyAsync(context, id, refuseOnSelf: false, user =>
        {
            user.IsDisabled = false;
            return users.UpdateAsync(user);
        });

    public Task<IResult> GrantAdministratorAsync(HttpContext context, Guid id) =>
        ApplyAsync(context, id, refuseOnSelf: false, async user =>
            await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false)
                ? IdentityResult.Success
                : await users.AddToRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false));

    public Task<IResult> RevokeAdministratorAsync(HttpContext context, Guid id) =>
        ApplyAsync(context, id, refuseOnSelf: true, async user =>
            await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false)
                ? await users.RemoveFromRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false)
                : IdentityResult.Success);

    /// <summary>For a user who lost their phone and passkeys: they sign in with the password alone and set up new factors.</summary>
    public Task<IResult> ResetSecondFactorsAsync(HttpContext context, Guid id) =>
        ApplyAsync(context, id, refuseOnSelf: true, async user =>
        {
            await users.SetTwoFactorEnabledAsync(user, enabled: false).ConfigureAwait(false);
            await users.ResetAuthenticatorKeyAsync(user).ConfigureAwait(false);
            foreach (var passkey in await users.GetPasskeysAsync(user).ConfigureAwait(false))
            {
                await users.RemovePasskeyAsync(user, passkey.CredentialId).ConfigureAwait(false);
            }

            // Sessions opened with the removed factors still count as two factors until they end.
            return await users.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        });

    /// <summary>Sets the account's own storage limit: null follows the default, 0 means no limit (ADR 0021).</summary>
    public Task<IResult> SetQuotaAsync(HttpContext context, Guid id, QuotaRequest request)
    {
        if (request.Bytes is < 0 or > StorageQuotaService.MaximumBytes)
        {
            return Task.FromResult<IResult>(TypedResults.ValidationProblem(
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["bytes"] = [$"The limit must be between 0 and {StorageQuotaService.MaximumBytes} bytes; 0 means no limit."],
                }));
        }

        return ApplyAsync(context, id, refuseOnSelf: false, user =>
        {
            user.QuotaBytes = request.Bytes;
            return users.UpdateAsync(user);
        });
    }

    private async Task<IResult> ApplyAsync(HttpContext context, Guid id, bool refuseOnSelf, Func<TidholdUser, Task<IdentityResult>> change)
    {
        if (await users.FindByIdAsync(id.ToString()).ConfigureAwait(false) is not { } user)
        {
            return TypedResults.NotFound();
        }

        if (refuseOnSelf && string.Equals(users.GetUserId(context.User), user.Id.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "Administrators cannot do this to their own account.");
        }

        var result = await change(user).ConfigureAwait(false);
        return result.Succeeded ? TypedResults.NoContent() : TypedResults.ValidationProblem(IdentityErrors.ToDictionary(result));
    }
}
