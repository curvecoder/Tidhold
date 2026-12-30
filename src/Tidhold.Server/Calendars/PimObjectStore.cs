using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Calendars;

/// <summary>How a write of an object ended.</summary>
internal enum PimWriteOutcome
{
    Created,
    Replaced,
    Deleted,
    NotFound,
    PreconditionFailed,
    UidConflict,
    CollectionFull,
}

/// <summary>
/// How a write ended, the entity tag of the object it left, when it left one, and the bytes it added to the collection,
/// negative when the new text is shorter than the one it replaced, or when the object was deleted.
/// </summary>
internal sealed record PimWriteResult(PimWriteOutcome Outcome, EntityTagHeaderValue? Tag = null, long AddedBytes = 0);

/// <summary>An object written, or a name removed, at a revision of its collection.</summary>
internal sealed record PimChange(string Name, long Revision, bool Removed);

/// <summary>
/// One page of the changes of a collection, in the order they were made, and the revision the client has once it read
/// them. <see cref="Truncated"/> tells that more changes follow that revision. <see cref="RemovalsSince"/> is the revision
/// after which the client still has to learn the removals: ahead of <see cref="Revision"/> during a first reading, whose
/// first page already left out what was removed before it.
/// </summary>
internal sealed record PimChangePage(List<PimChange> Changes, long Revision, long RemovalsSince, bool Truncated);

/// <summary>
/// The events, tasks and cards of the collections (ADR 0045). Each write runs in one transaction that first raises the
/// revision of the collection, which SQLite serializes, and then checks the preconditions against what is stored: two clients
/// cannot both replace the same version.
/// </summary>
internal sealed class PimObjectStore(TidholdDbContext database, IOptions<CalendarOptions> options, TimeProvider time)
{
    /// <summary>
    /// The most objects one read may ask for by name: SQLite binds each name as a parameter, and stays far under its limit
    /// of parameters with this many.
    /// </summary>
    public const int LargestRead = 500;

    /// <summary>The strong entity tag of an object, from the revision of its last change.</summary>
    public static EntityTagHeaderValue TagOf(long revision) => new($"\"{revision.ToString("x", CultureInfo.InvariantCulture)}\"");

    public Task<PimObject?> FindAsync(Guid collectionId, string name, CancellationToken cancellationToken) =>
        database.PimObjects.AsNoTracking().FirstOrDefaultAsync(item => item.CollectionId == collectionId && item.Name == name, cancellationToken);

    /// <summary>The objects of a collection, one at a time, so that a large calendar is never held whole in memory.</summary>
    public IAsyncEnumerable<PimObject> ListAsync(Guid collectionId) =>
        database.PimObjects.AsNoTracking().Where(item => item.CollectionId == collectionId).OrderBy(item => item.Name).AsAsyncEnumerable();

    /// <summary>The bytes the object <paramref name="name"/> holds now, and 0 when there is none.</summary>
    public Task<long> SizeOfAsync(Guid collectionId, string name, CancellationToken cancellationToken) =>
        database.PimObjects.Where(item => item.CollectionId == collectionId && item.Name == name).SumAsync(item => item.Size, cancellationToken);

    /// <summary>
    /// The objects of a collection whose component and time bounds may match a calendar query. The ones of the component
    /// <paramref name="absent"/> are left out.
    /// </summary>
    public IAsyncEnumerable<PimObject> QueryAsync(Guid collectionId, string? component, string? absent, long? startTicks, long? endTicks) =>
        database.PimObjects.AsNoTracking()
            .Where(item => item.CollectionId == collectionId)
            .Where(item => component == null || item.Component == component)
            .Where(item => absent == null || item.Component != absent)
            .Where(item => endTicks == null || item.StartTicks == null || item.StartTicks < endTicks)
            .Where(item => startTicks == null || item.EndTicks == null || item.EndTicks >= startTicks)
            .OrderBy(item => item.Name)
            .AsAsyncEnumerable();

    /// <summary>
    /// The objects of a collection whose names are given, in one read of at most <see cref="LargestRead"/> names. Without
    /// <paramref name="withData"/>, their text is left out: an answer that shows only entity tags never holds it in memory.
    /// </summary>
    public Task<Dictionary<string, PimObject>> FindManyAsync(Guid collectionId, IReadOnlyCollection<string> names, bool withData, CancellationToken cancellationToken)
    {
        var distinct = names.Distinct(StringComparer.Ordinal).Take(LargestRead).ToList();
        var matching = database.PimObjects.AsNoTracking().Where(item => item.CollectionId == collectionId && distinct.Contains(item.Name));
        var items = withData
            ? matching
            : matching.Select(item => new PimObject
            {
                Id = item.Id,
                CollectionId = item.CollectionId,
                Name = item.Name,
                Uid = item.Uid,
                Component = item.Component,
                StartTicks = item.StartTicks,
                EndTicks = item.EndTicks,
                Size = item.Size,
                Revision = item.Revision,
                ModifiedAt = item.ModifiedAt,
            });
        return items.ToDictionaryAsync(item => item.Name, StringComparer.Ordinal, cancellationToken);
    }

    /// <summary>
    /// The objects written after <paramref name="since"/>, and the names removed after <paramref name="removalsSince"/>, or none
    /// when it is null, at most <paramref name="limit"/> of them. Only names and revisions are read: the caller reads the objects of the page by
    /// batches. What a client writes meanwhile is left to the next call, so that no change falls between two pages. Null when the
    /// removals asked for are no longer all known.
    /// </summary>
    public async Task<PimChangePage?> ChangesAsync(Guid collectionId, long since, long? removalsSince, int limit, CancellationToken cancellationToken)
    {
        var revision = await database.PimCollections.Where(collection => collection.Id == collectionId)
            .Select(collection => collection.Revision)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);
        var changed = await database.PimObjects.AsNoTracking()
            .Where(item => item.CollectionId == collectionId && item.Revision > since && item.Revision <= revision)
            .OrderBy(item => item.Revision)
            .Take(limit + 1)
            .Select(item => new PimChange(item.Name, item.Revision, false))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var removed = removalsSince is { } floor
            ? await database.PimRemovals.AsNoTracking()
                .Where(removal => removal.CollectionId == collectionId && removal.Revision > floor && removal.Revision <= revision)
                .OrderBy(removal => removal.Revision)
                .Take(limit + 1)
                .Select(removal => new PimChange(removal.Name, removal.Revision, true))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false)
            : [];
        if (removalsSince is { } known && await PrunedRevisionOfAsync(collectionId, cancellationToken).ConfigureAwait(false) > known)
        {
            // Dropped while they were read.
            return null;
        }

        var all = changed.Concat(removed).OrderBy(change => change.Revision).ToList();
        if (all.Count > limit)
        {
            var page = all.GetRange(0, limit);
            return new PimChangePage(page, page[^1].Revision, removalsSince ?? revision, Truncated: true);
        }

        return new PimChangePage(all, revision, revision, Truncated: false);
    }

    /// <summary>Stores an object under <paramref name="name"/>, when the preconditions and the limits let it.</summary>
    public async Task<PimWriteResult> PutAsync(Guid collectionId, string name, string text, PimObjectFacts facts, WritePreconditions preconditions, CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var revision = await RaiseRevisionAsync(collectionId, cancellationToken).ConfigureAwait(false);
            var stored = await database.PimObjects.FirstOrDefaultAsync(item => item.CollectionId == collectionId && item.Name == name, cancellationToken).ConfigureAwait(false);
            var refusal = await RefusalAsync(collectionId, name, facts.Uid, stored, preconditions, cancellationToken).ConfigureAwait(false);
            if (refusal is not null)
            {
                return new PimWriteResult(refusal.Value);
            }

            var item = stored ?? new PimObject { Id = Guid.NewGuid(), CollectionId = collectionId, Name = name };
            item.Uid = facts.Uid;
            item.Component = facts.Component;
            item.StartTicks = facts.StartTicks;
            item.EndTicks = facts.EndTicks;
            var addedBytes = Encoding.UTF8.GetByteCount(text) - (stored?.Size ?? 0);
            item.Data = text;
            item.Size = addedBytes + (stored?.Size ?? 0);
            item.Revision = revision;
            item.ModifiedAt = time.GetUtcNow();
            if (stored is null)
            {
                database.PimObjects.Add(item);
            }

            // A name written again is no longer removed: the sync answers it as changed.
            await database.PimRemovals.Where(removal => removal.CollectionId == collectionId && removal.Name == name).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new PimWriteResult(stored is null ? PimWriteOutcome.Created : PimWriteOutcome.Replaced, TagOf(revision), addedBytes);
        }
    }

    /// <summary>Deletes an object, when the preconditions let it, and remembers its name for the clients that sync.</summary>
    public async Task<PimWriteResult> DeleteAsync(Guid collectionId, string name, WritePreconditions preconditions, CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var revision = await RaiseRevisionAsync(collectionId, cancellationToken).ConfigureAwait(false);
            var stored = await database.PimObjects.FirstOrDefaultAsync(item => item.CollectionId == collectionId && item.Name == name, cancellationToken).ConfigureAwait(false);
            if (stored is null)
            {
                return new PimWriteResult(PimWriteOutcome.NotFound);
            }

            if (!preconditions.Allow(TagOf(stored.Revision)))
            {
                return new PimWriteResult(PimWriteOutcome.PreconditionFailed);
            }

            var now = time.GetUtcNow();
            await ForgetOldRemovalsAsync(collectionId, now, revision, cancellationToken).ConfigureAwait(false);
            database.PimObjects.Remove(stored);
            database.PimRemovals.Add(new PimRemoval { Id = Guid.NewGuid(), CollectionId = collectionId, Name = name, Revision = revision, RemovedAt = now });
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return new PimWriteResult(PimWriteOutcome.Deleted, AddedBytes: -stored.Size);
        }
    }

    private Task<long> PrunedRevisionOfAsync(Guid collectionId, CancellationToken cancellationToken) =>
        database.PimCollections.Where(collection => collection.Id == collectionId).Select(collection => collection.PrunedRevision).FirstAsync(cancellationToken);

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

    private async Task<PimWriteOutcome?> RefusalAsync(
        Guid collectionId, string name, string uid, PimObject? stored, WritePreconditions preconditions, CancellationToken cancellationToken)
    {
        if (!preconditions.Allow(stored is null ? null : TagOf(stored.Revision)))
        {
            return PimWriteOutcome.PreconditionFailed;
        }

        if (await database.PimObjects.AnyAsync(item => item.CollectionId == collectionId && item.Uid == uid && item.Name != name, cancellationToken).ConfigureAwait(false))
        {
            return PimWriteOutcome.UidConflict;
        }

        var full = stored is null
            && await database.PimObjects.CountAsync(item => item.CollectionId == collectionId, cancellationToken).ConfigureAwait(false) >= options.Value.MaximumObjectsPerCollection;
        return full ? PimWriteOutcome.CollectionFull : null;
    }

    // Removals older than the retention are forgotten, and those further back than as many changes as a collection may hold
    // objects: events created and deleted without end would otherwise fill the database outside any quota. The newest one forgotten bounds the sync tokens still answered.
    private async Task ForgetOldRemovalsAsync(Guid collectionId, DateTimeOffset now, long revision, CancellationToken cancellationToken)
    {
        var cutoff = now - options.Value.ChangeRetention();
        var furthest = revision - options.Value.MaximumObjectsPerCollection;
        var old = database.PimRemovals.Where(removal => removal.CollectionId == collectionId && (removal.RemovedAt < cutoff || removal.Revision <= furthest));
        var newest = await old.MaxAsync(removal => (long?)removal.Revision, cancellationToken).ConfigureAwait(false);
        if (newest is not { } pruned)
        {
            return;
        }

        await old.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        await database.PimCollections.Where(collection => collection.Id == collectionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(collection => collection.PrunedRevision, pruned), cancellationToken)
            .ConfigureAwait(false);
    }
}
