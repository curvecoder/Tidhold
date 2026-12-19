using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>A share a user may open, and what they may do in it.</summary>
internal sealed record OpenedShare(Share Share, SpaceAccess Access);

/// <summary>
/// Decides from database ids alone, never from paths, whether a user may open a share (ADR 0009): its owner, or the highest
/// right among the user's own grant and the grants of their groups.
/// </summary>
internal sealed class ShareAccessReader(TidholdDbContext database)
{
    /// <summary>The share and the user's access, or nothing when it is unknown, not given to them or its owner is disabled.</summary>
    public async Task<OpenedShare?> FindAsync(Guid userId, Guid shareId, CancellationToken cancellationToken)
    {
        var share = await database.Shares.AsNoTracking()
            .Where(entry => entry.Id == shareId && database.Users.Any(user => user.Id == entry.OwnerId && !user.IsDisabled))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (share is null)
        {
            return null;
        }

        if (share.OwnerId == userId)
        {
            return new OpenedShare(share, SpaceAccess.Owner);
        }

        var rights = await GrantsOf(userId).Where(grant => grant.ShareId == shareId)
            .Select(grant => grant.Right)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rights.Count == 0 ? null : new OpenedShare(share, (SpaceAccess)rights.Max());
    }

    /// <summary>Grants given to the user directly or to one of their groups.</summary>
    public IQueryable<ShareGrant> GrantsOf(Guid userId) =>
        database.ShareGrants.AsNoTracking().Where(grant =>
            grant.UserId == userId
            || (grant.GroupId != null && database.GroupMembers.Any(member => member.UserId == userId && member.GroupId == grant.GroupId)));
}
