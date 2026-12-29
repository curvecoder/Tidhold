using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Accounts;
using Tidhold.Server.Api;
using Tidhold.Server.Data;
using Tidhold.Server.Dav;
using Tidhold.Server.Files;
using Tidhold.Server.Network;

namespace Tidhold.Server.Administration;

/// <summary>
/// Changes an administrator makes to another account. Changes that could lock the administrator out of their own account
/// (disable, revoke, second factor reset) are refused on themself. The account screen covers their own second factors.
/// Disabling an account and revoking the role are refused when they would leave no active administrator (ADR 0036).
/// </summary>
internal sealed class UserAccountChanges(
    UserManager<TidholdUser> users,
    AccountLinkService links,
    UserRequestLimits requestLimits,
    LastAdministratorCheck lastAdministrator,
    ApiTokenStore apiTokens,
    AppPasswordStore appPasswords,
    FileLockStore locks,
    SessionRevocations revocations,
    TimeProvider clock)
{
    public Task<IResult> DisableAsync(HttpContext context, Guid id) =>
        EndingSessionsAsync(at => ApplyKeepingAnAdministratorAsync(context, id, async user =>
        {
            user.IsDisabled = true;
            user.SessionsRevokedAt = at;
            await users.UpdateAsync(user).ConfigureAwait(false);

            // Links handed out before stay dead: enabling the account again must not revive a link given to the wrong person.
            await links.RevokeAllAsync(user.Id, context.RequestAborted).ConfigureAwait(false);

            // The same goes for API tokens and app passwords: a script or a device must not come back to life with the account
            // (ADR 0027, ADR 0041).
            await apiTokens.RevokeAllAsync(user.Id, context.RequestAborted).ConfigureAwait(false);
            await appPasswords.RevokeAllAsync(user.Id, context.RequestAborted).ConfigureAwait(false);
            locks.ForgetInSharesOfOthers(user.Id);

            // A new security stamp ends the account's sessions at their next check.
            return await users.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        }));

    public Task<IResult> EnableAsync(HttpContext context, Guid id) =>
        ApplyAsync(context, id, refuseOnSelf: false, user =>
        {
            user.IsDisabled = false;
            return users.UpdateAsync(user);
        });

    public async Task<IResult> GrantAdministratorAsync(HttpContext context, Guid id)
    {
        // A service account signs in with a token only, which administration never accepts (ADR 0041).
        if (await users.FindByIdAsync(id.ToString()).ConfigureAwait(false) is { IsServiceAccount: true })
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "A service account cannot be an administrator.");
        }

        return await ApplyAsync(context, id, refuseOnSelf: false, async user =>
            await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false)
                ? IdentityResult.Success
                : await users.AddToRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false)).ConfigureAwait(false);
    }

    public Task<IResult> RevokeAdministratorAsync(HttpContext context, Guid id) =>
        ApplyKeepingAnAdministratorAsync(context, id, async user =>
            await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false)
                ? await users.RemoveFromRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false)
                : IdentityResult.Success);

    /// <summary>For a user who lost their phone and passkeys: they sign in with the password alone and set up new factors.</summary>
    public Task<IResult> ResetSecondFactorsAsync(HttpContext context, Guid id) =>
        EndingSessionsAsync(at => ApplyAsync(context, id, refuseOnSelf: true, async user =>
        {
            user.SessionsRevokedAt = at;
            await users.SetTwoFactorEnabledAsync(user, enabled: false).ConfigureAwait(false);
            await users.ResetAuthenticatorKeyAsync(user).ConfigureAwait(false);
            await users.GenerateNewTwoFactorRecoveryCodesAsync(user, number: 0).ConfigureAwait(false);
            foreach (var passkey in await users.GetPasskeysAsync(user).ConfigureAwait(false))
            {
                await users.RemovePasskeyAsync(user, passkey.CredentialId).ConfigureAwait(false);
            }

            // Sessions opened with the removed factors still count as two factors until they end.
            return await users.UpdateSecurityStampAsync(user).ConfigureAwait(false);
        }));

    /// <summary>Sets the account's own storage limit: null follows the default, 0 means no limit (ADR 0021).</summary>
    public Task<IResult> SetQuotaAsync(HttpContext context, Guid id, QuotaRequest request)
    {
        if (request.Bytes is < 0 or > StorageQuotaService.MaximumBytes)
        {
            return Task.FromResult<IResult>(TypedResults.ValidationProblem(
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["bytes"] = [$"The limit must be between 0 and {StorageQuotaService.MaximumBytes} bytes, and 0 means no limit."],
                }));
        }

        return ApplyAsync(context, id, refuseOnSelf: false, user =>
        {
            user.QuotaBytes = request.Bytes;
            return users.UpdateAsync(user);
        });
    }

    /// <summary>Sets the account's own requests per window: null follows the global limit (ADR 0024).</summary>
    public async Task<IResult> SetRequestLimitAsync(HttpContext context, Guid id, RequestLimitRequest request)
    {
        if (request.Permits is < 1 or > UserRequestLimits.MaximumPermits)
        {
            return TypedResults.ValidationProblem(
                new Dictionary<string, string[]>(StringComparer.Ordinal)
                {
                    ["permits"] = [$"The limit must be between 1 and {UserRequestLimits.MaximumPermits} requests. Leave it empty to follow the global limit."],
                });
        }

        var result = await ApplyAsync(context, id, refuseOnSelf: false, user =>
        {
            user.RequestLimit = request.Permits;
            return users.UpdateAsync(user);
        }).ConfigureAwait(false);
        if (result is NoContent)
        {
            requestLimits.Set(id, request.Permits);
        }

        return result;
    }

    // The time of the end makes the check of its sessions come on their next request. Noted once the change is saved: a check made
    // before would find the account as it was.
    private async Task<IResult> EndingSessionsAsync(Func<DateTimeOffset, Task<IResult>> change)
    {
        var at = clock.GetUtcNow();
        var result = await change(at).ConfigureAwait(false);
        if (result is NoContent)
        {
            revocations.Record(at);
        }

        return result;
    }

    // The account is read again inside the transaction: read before it, its role or state could have changed meanwhile.
    private async Task<IResult> ApplyKeepingAnAdministratorAsync(HttpContext context, Guid id, Func<TidholdUser, Task<IdentityResult>> change)
    {
        var cancellationToken = context.RequestAborted;
        var transaction = await lastAdministrator.BeginAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var result = await ApplyAsync(context, id, refuseOnSelf: true, change, keepsAnAdministrator: true).ConfigureAwait(false);
            if (result is NoContent)
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return result;
        }
    }

    private async Task<IResult> ApplyAsync(
        HttpContext context, Guid id, bool refuseOnSelf, Func<TidholdUser, Task<IdentityResult>> change, bool keepsAnAdministrator = false)
    {
        if (await users.FindByIdAsync(id.ToString()).ConfigureAwait(false) is not { } user)
        {
            return TypedResults.NotFound();
        }

        if (refuseOnSelf && string.Equals(users.GetUserId(context.User), user.Id.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status409Conflict, detail: "Administrators cannot do this to their own account.");
        }

        if (keepsAnAdministrator && await lastAdministrator.IsLastActiveAdministratorAsync(user.Id, context.RequestAborted).ConfigureAwait(false))
        {
            return LastAdministratorCheck.Refusal();
        }

        var result = await change(user).ConfigureAwait(false);
        return result.Succeeded ? TypedResults.NoContent() : TypedResults.ValidationProblem(IdentityErrors.ToDictionary(result));
    }
}
