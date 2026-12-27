using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Hosting;
using Tidhold.Server.Security;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Emergency;

/// <summary>
/// Resets the administrator account that <c>tidholdctl recover-admin</c> named in the request file, at start, and stores the
/// link tidholdctl printed (ADR 0040). The account loses its password, second factors, passkeys, app passwords and sessions at
/// once, so that whoever took it over is out before the link is even opened. A request that cannot be applied is moved aside
/// and its reason logged.
/// </summary>
internal sealed partial class AdministratorRecoveryRequest(
    IServiceScopeFactory scopes,
    IOptions<EmergencyOptions> options,
    IOptions<StorageOptions> storage,
    IRequestFileAuthorCheck authors,
    ISecurityEventLog securityLog,
    TimeProvider clock,
    ILogger<AdministratorRecoveryRequest> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => ApplyAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Applies the request file, if there is one.</summary>
    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        var request = new StartRequestFile(Path.Combine(storage.Value.DataDirectory, options.Value.AdministratorRecoveryRequestFile), authors, logger);
        if (await request.ReadAsync(cancellationToken).ConfigureAwait(false) is not { } lines)
        {
            return;
        }

        var (order, error) = AdministratorRecoveryOrder.Parse(lines);
        if (order is null)
        {
            request.Refuse(error ?? "it cannot be read.");
            return;
        }

        if (order.ExpiresAt <= clock.GetUtcNow())
        {
            request.Refuse("its link has already expired. Run tidholdctl recover-admin again.");
            return;
        }

        if (order.ExpiresAt > clock.GetUtcNow() + options.Value.MaximumRecoveryLinkLifetime)
        {
            request.Refuse($"its link would work for longer than {EmergencyOptions.SectionName}:MaximumRecoveryLinkLifetime. Run tidholdctl recover-admin with a shorter Tidhold:Releases:RecoveryLinkLifetime.");
            return;
        }

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var now = clock.GetUtcNow();
            if (await RecoverAsync(scope.ServiceProvider, order, now, cancellationToken).ConfigureAwait(false) is { } refusal)
            {
                request.Refuse(refusal);
                return;
            }

            scope.ServiceProvider.GetRequiredService<SessionRevocations>().Record(now);
        }

        securityLog.Record(new SecurityEvent(
            SecurityEventKind.AdministratorRecoveryRequested,
            null,
            ActivityRecorder.ControlToolName,
            [new("by", ActivityRecorder.ControlToolName), new("user", order.UserName)]));
        LogRecovered(order.UserName, order.ExpiresAt);
        request.Delete();
    }

    // One write transaction: the account is reset and the link stored together, or nothing changes.
    private static async Task<string?> RecoverAsync(IServiceProvider services, AdministratorRecoveryOrder order, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var database = services.GetRequiredService<TidholdDbContext>();
        var users = services.GetRequiredService<UserManager<TidholdUser>>();
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (await users.FindByNameAsync(order.UserName).ConfigureAwait(false) is not { } user)
            {
                return $"no account is named {order.UserName}.";
            }

            if (user.IsServiceAccount)
            {
                return $"{order.UserName} is a service account. It has no password and can never be an administrator.";
            }

            if (await GrantAdministratorAsync(users, user, order.MakeAdministrator).ConfigureAwait(false) is { } refusal)
            {
                return refusal;
            }

            if (await ResetAsync(users, user, now).ConfigureAwait(false) is { } failure)
            {
                return failure;
            }

            await database.AppPasswords.Where(password => password.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await database.ApiTokens.Where(token => token.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await database.AccountLinks.Where(link => link.UserId == user.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await services.GetRequiredService<AccountLinkService>()
                .StoreAsync(user.Id, AccountLinkPurpose.AdministratorRecovery, order.TokenHash, order.ExpiresAt, cancellationToken)
                .ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    private static async Task<string?> GrantAdministratorAsync(UserManager<TidholdUser> users, TidholdUser user, bool makeAdministrator)
    {
        if (await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false))
        {
            return null;
        }

        if (!makeAdministrator)
        {
            return $"{user.UserName} is not an administrator. Add --make-administrator to make it one.";
        }

        var granted = await users.AddToRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false);
        return granted.Succeeded ? null : Describe(granted);
    }

    // The password goes too: whoever took the account over may know it, and the link sets the next one. Without a password,
    // second factor or passkey, the account cannot be opened at all until the link is used. A new security stamp ends its
    // sessions, the re-authentication marks with them.
    private static async Task<string?> ResetAsync(UserManager<TidholdUser> users, TidholdUser user, DateTimeOffset now)
    {
        user.IsDisabled = false;
        user.SessionsRevokedAt = now;
        var steps = new List<Func<Task<IdentityResult>>>
        {
            () => users.UpdateAsync(user),
            () => users.SetTwoFactorEnabledAsync(user, enabled: false),
            () => users.ResetAuthenticatorKeyAsync(user),
            () => users.SetLockoutEndDateAsync(user, lockoutEnd: null),
        };
        if (await users.HasPasswordAsync(user).ConfigureAwait(false))
        {
            steps.Add(() => users.RemovePasswordAsync(user));
        }

        foreach (var passkey in await users.GetPasskeysAsync(user).ConfigureAwait(false))
        {
            steps.Add(() => users.RemovePasskeyAsync(user, passkey.CredentialId));
        }

        steps.Add(() => users.UpdateSecurityStampAsync(user));
        foreach (var step in steps)
        {
            var result = await step().ConfigureAwait(false);
            if (!result.Succeeded)
            {
                return Describe(result);
            }
        }

        // The recovery codes belong to the removed authenticator app: one saved by an intruder must not count later.
        await users.GenerateNewTwoFactorRecoveryCodesAsync(user, number: 0).ConfigureAwait(false);

        return null;
    }

    private static string Describe(IdentityResult result) => string.Join(' ', result.Errors.Select(error => error.Description));

    [LoggerMessage(Level = LogLevel.Warning, Message = "tidholdctl reset the administrator account {UserName}. Its recovery link works until {ExpiresAt}.")]
    private partial void LogRecovered(string userName, DateTimeOffset expiresAt);
}
