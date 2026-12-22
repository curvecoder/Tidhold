using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Calendars;

/// <summary>A collection a user may open, what they may do in it, and the name of its owner.</summary>
internal sealed record OpenedCollection(PimCollection Collection, SpaceAccess Access, string OwnerName)
{
    public bool IsOwner => Access == SpaceAccess.Owner;

    public bool MayWrite => Access >= SpaceAccess.Write;
}

/// <summary>
/// Decides from database ids alone whether a user may open a calendar or an address book (ADR 0045): its owner, or the
/// highest right among the user's own grant and the grants of their groups, as for a share (ADR 0009). A collection of a
/// disabled account opens for no one, and neither does a collection in the trash (ADR 0048).
/// </summary>
internal sealed class PimAccessReader(TidholdDbContext database)
{
    /// <summary>The collection of this kind and the user's access, or null when it is unknown or not given to them.</summary>
    public async Task<OpenedCollection?> OpenAsync(Guid userId, PimKind kind, Guid collectionId, CancellationToken cancellationToken)
    {
        var found = await database.PimCollections.AsNoTracking()
            .Where(collection => collection.Id == collectionId && collection.Kind == kind && collection.DeletedAt == null)
            .Join(database.Users.Where(user => !user.IsDisabled), collection => collection.OwnerId, user => user.Id, (collection, user) => new { collection, user.DisplayName })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (found is null)
        {
            return null;
        }

        if (found.collection.OwnerId == userId)
        {
            return new OpenedCollection(found.collection, SpaceAccess.Owner, found.DisplayName);
        }

        var rights = await GrantsOf(userId).Where(grant => grant.CollectionId == collectionId)
            .Select(grant => grant.Right)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rights.Count == 0 ? null : new OpenedCollection(found.collection, (SpaceAccess)rights.Max(), found.DisplayName);
    }

    /// <summary>The user's own collections of this kind, then the ones shared with them, each once with its highest right.</summary>
    public async Task<List<OpenedCollection>> ListAsync(Guid userId, PimKind kind, CancellationToken cancellationToken)
    {
        var owned = await database.PimCollections.AsNoTracking()
            .Where(collection => collection.OwnerId == userId && collection.Kind == kind && collection.DeletedAt == null)
            .OrderBy(collection => collection.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var shared = await SharedWithAsync(userId, kind, cancellationToken).ConfigureAwait(false);
        return [.. owned.Select(collection => new OpenedCollection(collection, SpaceAccess.Owner, string.Empty)), .. shared];
    }

    /// <summary>The collections of this kind other accounts gave the user, each once with its highest right.</summary>
    public async Task<List<OpenedCollection>> SharedWithAsync(Guid userId, PimKind? kind, CancellationToken cancellationToken)
    {
        var granted = await GrantsOf(userId)
            .Join(database.PimCollections.Where(collection => collection.OwnerId != userId && collection.DeletedAt == null && (kind == null || collection.Kind == kind)), grant => grant.CollectionId, collection => collection.Id, (grant, collection) => new { grant.Right, collection })
            .Join(database.Users.Where(user => !user.IsDisabled), entry => entry.collection.OwnerId, user => user.Id, (entry, user) => new { entry.Right, entry.collection, user.DisplayName })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return
        [
            .. granted.GroupBy(entry => entry.collection.Id)
                .Select(entries => entries.MaxBy(entry => entry.Right) ?? entries.First())
                .OrderBy(entry => entry.collection.CreatedAt)
                .Select(entry => new OpenedCollection(entry.collection, (SpaceAccess)entry.Right, entry.DisplayName)),
        ];
    }

    /// <summary>Grants given to the user directly or to one of their groups.</summary>
    public IQueryable<PimGrant> GrantsOf(Guid userId) =>
        database.PimGrants.AsNoTracking().Where(grant =>
            grant.UserId == userId
            || (grant.GroupId != null && database.GroupMembers.Any(member => member.UserId == userId && member.GroupId == grant.GroupId)));
}
