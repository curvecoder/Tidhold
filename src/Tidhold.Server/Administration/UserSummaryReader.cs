using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Administration;

/// <summary>Builds the administration view of accounts in a fixed number of queries, whatever the number of users.</summary>
internal sealed class UserSummaryReader(TidholdDbContext database, UserManager<TidholdUser> users, TimeProvider timeProvider)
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

        return [.. accounts.Select(user => Summarize(user, administrators.Contains(user.Id), passkeys.GetValueOrDefault(user.Id)))];
    }

    public async Task<UserSummary> ReadAsync(TidholdUser user, CancellationToken cancellationToken)
    {
        var isAdministrator = await users.IsInRoleAsync(user, AccountRoles.Administrator).ConfigureAwait(false);
        var passkeyCount = await database.UserPasskeys.CountAsync(passkey => passkey.UserId == user.Id, cancellationToken).ConfigureAwait(false);
        return Summarize(user, isAdministrator, passkeyCount);
    }

    private UserSummary Summarize(TidholdUser user, bool isAdministrator, int passkeyCount)
    {
        var lockedUntil = user.LockoutEnd > timeProvider.GetUtcNow() ? user.LockoutEnd : null;
        return new UserSummary(
            user.Id,
            user.UserName ?? string.Empty,
            user.DisplayName,
            isAdministrator,
            user.IsDisabled,
            user.PasswordHash is null,
            user.TwoFactorEnabled,
            passkeyCount,
            lockedUntil);
    }
}
