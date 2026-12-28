using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Calendars;

/// <summary>An object of an imported file that passed the checks of a device's write, ready to be stored.</summary>
/// <param name="Name">The resource name it takes when it is new. An object replaced keeps its own.</param>
/// <param name="Bytes">The size of its text in UTF-8, which counts in the owner's storage.</param>
/// <param name="Position">Its rank in the file, from 1.</param>
/// <param name="Label">The name of the card or the summary of the event, empty when it has none.</param>
internal sealed record PimImportObject(string Name, string Text, PimObjectFacts Facts, long Bytes, int Position, string Label);

/// <summary>Why an import stopped before its last object.</summary>
internal enum PimImportStop
{
    None,
    CollectionFull,
    Quota,
}

/// <summary>
/// What an import stored: new objects, objects replaced because the collection held their <c>UID</c>, objects left as they
/// were because the collection held them word for word, the objects left unwritten after a stop, and the bytes added to the
/// collection, negative when the replacements are shorter.
/// </summary>
internal sealed record PimImportOutcome(int Imported, int Updated, int Unchanged, PimImportStop Stop, int NotImported, long AddedBytes)
{
    /// <summary>Changed dates of an event the collection holds, left out: they would have replaced the whole event.</summary>
    public IReadOnlyList<PimImportObject> Occurrences { get; init; } = [];
}

/// <summary>
/// Stores the objects of an imported file in one transaction, which first raises the revision of the collection, as a
/// device's write does: SQLite serializes it with the writes of devices, so the checks of the <c>UID</c>, of the count and
/// of the storage hold until it commits.
/// </summary>
internal sealed class PimImportWriter(TidholdDbContext database, IOptions<CalendarOptions> options, TimeProvider time)
{
    /// <summary>
    /// New rows added before they are saved and forgotten by the context, so that an import of thousands of objects never
    /// keeps all of them tracked at once.
    /// </summary>
    private const int RowsPerSave = 100;

    /// <summary>
    /// Stores <paramref name="objects"/> in their order. An object whose <c>UID</c> the collection already holds replaces it
    /// under its own name, unless the stored text is the same: then nothing is written and devices have nothing to fetch.
    /// The import stops before the first object that would pass the collection's limit or <paramref name="availableBytes"/>:
    /// the objects stored before it stay, and no object is ever written in part.
    /// </summary>
    public async Task<PimImportOutcome> WriteAsync(Guid collectionId, IReadOnlyList<PimImportObject> objects, long availableBytes, CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var revision = await RaiseRevisionAsync(collectionId, cancellationToken).ConfigureAwait(false);
            var stored = await StoredAsync(collectionId, cancellationToken).ConfigureAwait(false);
            var count = stored.Count;
            var (imported, updated, unchanged, added, pending) = (0, 0, 0, 0L, 0);
            var occurrences = new List<PimImportObject>();
            var stop = PimImportStop.None;
            foreach (var item in objects)
            {
                var existing = stored.GetValueOrDefault(item.Facts.Uid);
                if (existing is not null && await HoldsSameTextAsync(collectionId, existing, item, cancellationToken).ConfigureAwait(false))
                {
                    unchanged++;
                    continue;
                }

                if (existing is not null && item.Facts.IsOccurrenceOnly)
                {
                    occurrences.Add(item);
                    continue;
                }

                stop = StopBefore(item, existing, count, added, availableBytes);
                if (stop != PimImportStop.None)
                {
                    break;
                }

                // Each object takes its own revision, so that a sync answer cut after any of them leads to the next one.
                var objectRevision = revision + imported + updated;
                if (existing is null)
                {
                    database.PimObjects.Add(NewObject(collectionId, item, objectRevision));
                    stored[item.Facts.Uid] = new StoredObject(item.Name, item.Bytes);
                    (imported, count, pending) = (imported + 1, count + 1, pending + 1);
                }
                else
                {
                    await ReplaceAsync(collectionId, existing.Name, item, objectRevision, cancellationToken).ConfigureAwait(false);
                    updated++;
                }

                added += item.Bytes - (existing?.Size ?? 0);
                pending = await SaveWhenManyAsync(pending, cancellationToken).ConfigureAwait(false);
            }

            var written = imported + updated;
            var outcome = new PimImportOutcome(imported, updated, unchanged, stop, objects.Count - written - unchanged - occurrences.Count, added) { Occurrences = occurrences };
            if (written > 0)
            {
                await SaveLastAsync(collectionId, revision + written - 1, cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            return outcome;
        }
    }

    private async Task<int> SaveWhenManyAsync(int pending, CancellationToken cancellationToken)
    {
        if (pending < RowsPerSave)
        {
            return pending;
        }

        await SaveAsync(cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private async Task SaveLastAsync(Guid collectionId, long revision, CancellationToken cancellationToken)
    {
        await SaveAsync(cancellationToken).ConfigureAwait(false);
        await database.PimCollections.Where(collection => collection.Id == collectionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(collection => collection.Revision, revision), cancellationToken)
            .ConfigureAwait(false);
    }

    private PimImportStop StopBefore(PimImportObject item, StoredObject? existing, int count, long added, long availableBytes)
    {
        if (existing is null && count >= options.Value.MaximumObjectsPerCollection)
        {
            return PimImportStop.CollectionFull;
        }

        return added + item.Bytes - (existing?.Size ?? 0) > availableBytes ? PimImportStop.Quota : PimImportStop.None;
    }

    // Only an object of the same size is read back, so a file of edited objects costs no more than before.
    private async Task<bool> HoldsSameTextAsync(Guid collectionId, StoredObject existing, PimImportObject item, CancellationToken cancellationToken)
    {
        if (existing.Size != item.Bytes)
        {
            return false;
        }

        var text = await database.PimObjects.AsNoTracking()
            .Where(stored => stored.CollectionId == collectionId && stored.Name == existing.Name)
            .Select(stored => stored.Data)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return string.Equals(text, item.Text, StringComparison.Ordinal);
    }

    private async Task<long> RaiseRevisionAsync(Guid collectionId, CancellationToken cancellationToken)
    {
        await database.PimCollections.Where(collection => collection.Id == collectionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(collection => collection.Revision, collection => collection.Revision + 1), cancellationToken)
            .ConfigureAwait(false);
        return await database.PimCollections.Where(collection => collection.Id == collectionId)
            .Select(collection => collection.Revision)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // The objects of the collection by UID, without their text: enough to replace them and to count them.
    private async Task<Dictionary<string, StoredObject>> StoredAsync(Guid collectionId, CancellationToken cancellationToken)
    {
        var rows = await database.PimObjects.AsNoTracking()
            .Where(item => item.CollectionId == collectionId)
            .Select(item => new { item.Uid, item.Name, item.Size })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var stored = new Dictionary<string, StoredObject>(rows.Count, StringComparer.Ordinal);
        foreach (var row in rows)
        {
            stored.TryAdd(row.Uid, new StoredObject(row.Name, row.Size));
        }

        return stored;
    }

    private PimObject NewObject(Guid collectionId, PimImportObject item, long revision) => new()
    {
        Id = Guid.NewGuid(),
        CollectionId = collectionId,
        Name = item.Name,
        Uid = item.Facts.Uid,
        Component = item.Facts.Component,
        StartTicks = item.Facts.StartTicks,
        EndTicks = item.Facts.EndTicks,
        Data = item.Text,
        Size = item.Bytes,
        Revision = revision,
        ModifiedAt = time.GetUtcNow(),
    };

    private Task<int> ReplaceAsync(Guid collectionId, string name, PimImportObject item, long revision, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return database.PimObjects.Where(stored => stored.CollectionId == collectionId && stored.Name == name)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(stored => stored.Uid, item.Facts.Uid)
                    .SetProperty(stored => stored.Component, item.Facts.Component)
                    .SetProperty(stored => stored.StartTicks, item.Facts.StartTicks)
                    .SetProperty(stored => stored.EndTicks, item.Facts.EndTicks)
                    .SetProperty(stored => stored.Data, item.Text)
                    .SetProperty(stored => stored.Size, item.Bytes)
                    .SetProperty(stored => stored.Revision, revision)
                    .SetProperty(stored => stored.ModifiedAt, now),
                cancellationToken);
    }

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        database.ChangeTracker.Clear();
    }

    private sealed record StoredObject(string Name, long Size);
}
