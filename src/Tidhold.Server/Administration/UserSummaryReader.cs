using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Administration;

/// <summary>
/// Builds the administration view of accounts in a fixed number of queries, whatever the number of users. The storage used
/// comes from the usage cache and walks only the homes whose value expired.
/// </summary>
internal sealed class UserSummaryReader(TidholdDbContext database, UserManager<TidholdUser> users, StorageQuotaService quotas, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<UserSummary>> ReadAllAsync(CancellationToken cancellationToken)
    {
        var accounts = await database.Users.AsNoTracking().OrderBy(user => user.UserName).ToListAsync(cancellationToken).ConfigureAwait(false);
        var administrators = (await users.GetUsersInRoleAsync(AccountRoles.Administrator).ConfigureAwait(false)).Select(user => user.Id).ToHashSet();
        var passkeys = await database.UserPasskeys
            .GroupBy(passkey => passkey.UserId)
            .Select(group => new { UserId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.UserId, entry => entry.Count, cancellationToken)
            .ConfigureAwait(false);
        var tokens = await database.ApiTokens
            .GroupBy(token => token.UserId)
            .Select(group => new { UserId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(entry => entry.UserId, entry => entry.Count, cancellationToken)
            .ConfigureAwait(false);

        var summaries = new List<UserSummary>(accounts.Count);
        foreach (var user in accounts)
        {
            var used = await quotas.UsageOfAsync(user.Id, cancellationToken).ConfigureAwait(false);
            summaries.Add(Summarize(user, administrators.Contains(user.Id), passkeys.GetValueOrDefault(user.Id), used, tokens.GetValueOrDefault(user.Id)));
        }

        return summaries;
    }

    public async Task<UserSummary> ReadAsync(TidholdUser user, CancellationToken cancellationToken)
    {
        var isAdministrator = await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false);
        var passkeyCount = await database.UserPasskeys.CountAsync(passkey => passkey.UserId == user.Id, cancellationToken).ConfigureAwait(false);
        var used = await quotas.UsageOfAsync(user.Id, cancellationToken).ConfigureAwait(false);
        var tokenCount = await database.ApiTokens.CountAsync(token => token.UserId == user.Id, cancellationToken).ConfigureAwait(false);
        return Summarize(user, isAdministrator, passkeyCount, used, tokenCount);
    }

    private UserSummary Summarize(TidholdUser user, bool isAdministrator, int passkeyCount, long usedBytes, int tokenCount)
    {
        var lockedUntil = user.LockoutEnd > timeProvider.GetUtcNow() ? user.LockoutEnd : null;
        return new UserSummary(
            user.Id,
            user.UserName ?? string.Empty,
            user.DisplayName,
            isAdministrator,
            user.IsDisabled,
            user.PasswordHash is null && !user.IsServiceAccount,
            user.TwoFactorEnabled,
            passkeyCount,
            lockedUntil,
            user.QuotaBytes,
            quotas.LimitFrom(user.QuotaBytes),
            usedBytes,
            user.RequestLimit,
            user.IsServiceAccount,
            tokenCount);
    }
}
