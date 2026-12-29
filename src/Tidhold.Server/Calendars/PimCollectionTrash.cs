using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Calendars;

/// <summary>A calendar or an address book in the trash, with the number and the bytes of its objects.</summary>
internal sealed record TrashedCollection(Guid Id, PimKind Kind, string Name, int Count, long Size, DateTimeOffset DeletedAt);

/// <summary>Why a calendar or an address book could not leave the trash.</summary>
internal enum PimRestoreFailure
{
    /// <summary>The account already holds the most collections it may.</summary>
    TooManyCollections,

    /// <summary>No numbered name fits the length a name may have.</summary>
    NameUnavailable,
}

/// <summary>The name a collection came back under, or why it did not.</summary>
internal sealed record PimRestore(PimKind Kind, string? Name, PimRestoreFailure? Failure);

/// <summary>
/// The calendars and address books of an account waiting in its trash (ADR 0048): listed with the files, restored with their
/// objects and their grants, deleted for good on demand or when the retention of the trash has passed.
/// </summary>
internal sealed class PimCollectionTrash(TidholdDbContext database, PimCollectionStore store, IOptions<CalendarOptions> options, StorageUsageCache usages)
{
    /// <summary>Highest number tried after a name when the original name is taken, as for files.</summary>
    private const int MaximumNameNumber = 999;

    /// <summary>The collections of the owner's trash, newest first, all of them or those a search finds.</summary>
    public async Task<List<TrashedCollection>> ListAsync(Guid ownerId, Files.NameSearch? search, int limit, CancellationToken cancellationToken)
    {
        var trashed = database.PimCollections.AsNoTracking().Where(collection => collection.OwnerId == ownerId && collection.DeletedAt != null);
        if (search is not null)
        {
            var names = await trashed.Select(collection => new { collection.Id, collection.Name }).ToListAsync(cancellationToken).ConfigureAwait(false);
            var found = names.Where(collection => search.Matches(collection.Name)).Select(collection => collection.Id).ToList();
            trashed = trashed.Where(collection => found.Contains(collection.Id));
        }

        return await trashed
            .OrderByDescending(collection => collection.DeletedAt)
            .Take(limit)
            .Select(collection => new TrashedCollection(
                collection.Id,
                collection.Kind,
                collection.Name,
                database.PimObjects.Count(item => item.CollectionId == collection.Id),
                database.PimObjects.Where(item => item.CollectionId == collection.Id).Sum(item => (long?)item.Size) ?? 0,
                collection.DeletedAt ?? DateTimeOffset.MinValue))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Puts the collection back with its objects and grants, under a numbered name when its own is taken, or null when the
    /// owner has no such collection in the trash. Its revision moves past every sync token given before, so that the clients
    /// that knew it read it whole again. The count and the change run in one transaction, as a creation does.
    /// </summary>
    public async Task<PimRestore?> RestoreAsync(Guid ownerId, Guid id, CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var collection = await database.PimCollections
                .FirstOrDefaultAsync(entry => entry.Id == id && entry.OwnerId == ownerId && entry.DeletedAt != null, cancellationToken)
                .ConfigureAwait(false);
            if (collection is null)
            {
                return null;
            }

            if (await store.CountAsync(ownerId, cancellationToken).ConfigureAwait(false) >= options.Value.MaximumCollectionsPerAccount)
            {
                return new PimRestore(collection.Kind, null, PimRestoreFailure.TooManyCollections);
            }

            var taken = await database.PimCollections
                .Where(entry => entry.OwnerId == ownerId && entry.Kind == collection.Kind && entry.DeletedAt == null)
                .Select(entry => entry.Name)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            if (FreeName(collection.Name, taken.ToHashSet(StringComparer.OrdinalIgnoreCase)) is not { } name)
            {
                return new PimRestore(collection.Kind, null, PimRestoreFailure.NameUnavailable);
            }

            // A token given before the deletion names a revision below the pruned one, which the sync report refuses: the
            // client then reads the whole collection, as it must after the collection left its home and came back.
            collection.Name = name;
            collection.DeletedAt = null;
            collection.Revision++;
            collection.PrunedRevision = collection.Revision;
            await database.PimRemovals.Where(removal => removal.CollectionId == id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new PimRestore(collection.Kind, name, null);
        }
    }

    /// <summary>Deletes for good a collection of the owner's trash, with its objects and grants. False when there is none.</summary>
    public async Task<bool> DeleteForeverAsync(Guid ownerId, Guid id, CancellationToken cancellationToken)
    {
        var deleted = await database.PimCollections.Where(entry => entry.Id == id && entry.OwnerId == ownerId && entry.DeletedAt != null)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        Forget(ownerId, deleted);
        return deleted > 0;
    }

    /// <summary>Deletes for good every collection of the owner's trash.</summary>
    public async Task DeleteAllAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var deleted = await database.PimCollections.Where(entry => entry.OwnerId == ownerId && entry.DeletedAt != null)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        Forget(ownerId, deleted);
    }

    /// <summary>Deletes for good the collections deleted before <paramref name="expiry"/>, a batch at a time.</summary>
    public async Task<int> PurgeExpiredAsync(DateTimeOffset expiry, int batchSize, CancellationToken cancellationToken)
    {
        var purged = 0;
        while (true)
        {
            var batch = await database.PimCollections.AsNoTracking()
                .Where(entry => entry.DeletedAt != null && entry.DeletedAt < expiry)
                .OrderBy(entry => entry.DeletedAt)
                .Take(batchSize)
                .Select(entry => new { entry.Id, entry.OwnerId })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var ids = batch.Select(entry => entry.Id).ToList();

            // Asked again: one may have been restored since it was read.
            purged += await database.PimCollections.Where(entry => ids.Contains(entry.Id) && entry.DeletedAt != null && entry.DeletedAt < expiry).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            foreach (var owner in batch.Select(entry => entry.OwnerId).Distinct())
            {
                usages.Forget(owner);
            }

            if (batch.Count < batchSize)
            {
                return purged;
            }
        }
    }

    private string? FreeName(string name, HashSet<string> taken)
    {
        for (var number = 1; number <= MaximumNameNumber; number++)
        {
            var candidate = number == 1 ? name : NumberedName.Of(name, number, isFolder: true);
            if (!store.IsValidName(candidate))
            {
                return null;
            }

            if (!taken.Contains(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    // The only way the bytes of a calendar leave an account: its cached usage would otherwise refuse writes until it expires.
    private void Forget(Guid ownerId, int deleted)
    {
        if (deleted > 0)
        {
            usages.Forget(ownerId);
        }
    }
}
