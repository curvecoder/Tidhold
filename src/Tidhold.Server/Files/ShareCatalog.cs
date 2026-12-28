using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>Reads shares with the names of their grantees, for the share lists.</summary>
internal sealed class ShareCatalog(TidholdDbContext database, ShareAccessReader access)
{
    public async Task<IReadOnlyList<ShareSummary>> OwnedAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var shares = await database.Shares.AsNoTracking()
            .Where(share => share.OwnerId == ownerId)
            .Include(share => share.Grants)
            .OrderBy(share => share.Path)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return await SummarizeAsync(shares, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The share with its grants, or nothing when it was deleted meanwhile.</summary>
    public async Task<ShareSummary?> DescribeAsync(Guid shareId, CancellationToken cancellationToken)
    {
        var share = await database.Shares.AsNoTracking().Include(entry => entry.Grants).FirstOrDefaultAsync(entry => entry.Id == shareId, cancellationToken).ConfigureAwait(false);
        return share is null ? null : (await SummarizeAsync([share], cancellationToken).ConfigureAwait(false))[0];
    }

    public async Task<IReadOnlyList<IncomingShare>> IncomingAsync(Guid userId, CancellationToken cancellationToken)
    {
        var grants = await access.GrantsOf(userId)
            .Join(database.Shares, grant => grant.ShareId, share => share.Id, (grant, share) => new { share.Id, share.Path, share.IsFile, share.OwnerId, grant.Right })
            .Join(database.Users.Where(user => !user.IsDisabled), entry => entry.OwnerId, user => user.Id, (entry, user) => new { entry.Id, entry.Path, entry.IsFile, entry.OwnerId, entry.Right, user.DisplayName })
            .Where(entry => entry.OwnerId != userId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            .. grants.GroupBy(entry => entry.Id)
                .Select(byShare => byShare.MaxBy(entry => entry.Right) ?? byShare.First())
                .Select(entry => new IncomingShare(entry.Id, NameOf(entry.Path), entry.IsFile, entry.DisplayName, ShareRightText.Of(entry.Right)))
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase),
        ];
    }

    private async Task<IReadOnlyList<ShareSummary>> SummarizeAsync(List<Share> shares, CancellationToken cancellationToken)
    {
        var userIds = shares.SelectMany(share => share.Grants).Select(grant => grant.UserId).OfType<Guid>().ToHashSet();
        var groupIds = shares.SelectMany(share => share.Grants).Select(grant => grant.GroupId).OfType<Guid>().ToHashSet();
        var userNames = await database.Users.AsNoTracking().Where(user => userIds.Contains(user.Id))
            .ToDictionaryAsync(user => user.Id, user => user.DisplayName, cancellationToken).ConfigureAwait(false);
        var groupNames = await database.Groups.AsNoTracking().Where(group => groupIds.Contains(group.Id))
            .ToDictionaryAsync(group => group.Id, group => group.Name, cancellationToken).ConfigureAwait(false);

        GrantSummary Describe(ShareGrant grant) => grant.UserId is { } user
            ? new GrantSummary("user", user, userNames.GetValueOrDefault(user, string.Empty), ShareRightText.Of(grant.Right))
            : new GrantSummary("group", grant.GroupId ?? Guid.Empty, groupNames.GetValueOrDefault(grant.GroupId ?? Guid.Empty, string.Empty), ShareRightText.Of(grant.Right));

        return [.. shares.Select(share => new ShareSummary(share.Id, share.OwnerId, share.Path, NameOf(share.Path), share.IsFile, [.. share.Grants.Select(Describe).OrderBy(grant => grant.Name, StringComparer.OrdinalIgnoreCase)]))];
    }

    private static string NameOf(string path) => path[(path.LastIndexOf('/') + 1)..];
}
