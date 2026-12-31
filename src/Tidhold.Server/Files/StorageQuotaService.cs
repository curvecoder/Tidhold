using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>
/// Storage limit of each account and what it uses: the home, the trash, the versions of files and the events, tasks and cards
/// of its calendars and address books together (ADRs 0021, 0028, 0045). The parts of unfinished uploads count too (ADR 0059).
/// </summary>
internal sealed class StorageQuotaService(TidholdDbContext database, StorageUsageCache cache, TimeProvider timeProvider, IOptions<QuotaOptions> options)
{
    /// <summary>
    /// The largest limit an administrator can set: the largest whole number the interface reads exactly, far above any disk,
    /// which also keeps the sums of the upload checks away from an overflow.
    /// </summary>
    public const long MaximumBytes = 9_007_199_254_740_992;

    /// <summary>The limit that applies with an account's own setting <paramref name="ownBytes"/>, or null when there is none.</summary>
    public long? LimitFrom(long? ownBytes) => (ownBytes ?? options.Value.DefaultBytes) is var limit and > 0 ? limit : null;

    public async Task<long?> LimitOfAsync(Guid userId, CancellationToken cancellationToken)
    {
        var own = await database.Users.Where(user => user.Id == userId).Select(user => user.QuotaBytes).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return LimitFrom(own);
    }

    /// <summary>Bytes of the account, with those of its unfinished uploads in parts.</summary>
    public async Task<long> UsageOfAsync(Guid userId, CancellationToken cancellationToken) =>
        await StoredAsync(userId, cancellationToken).ConfigureAwait(false) + await WaitingAsync(userId, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Holds <paramref name="neededBytes"/> of what the account <paramref name="userId"/> has left for one upload, so that uploads
    /// running at once cannot each use the same room. Dispose the reservation when the upload ends.
    /// <paramref name="ownWaitingBytes"/> are bytes of this same upload that arrived in parts: they do not count against it.
    /// </summary>
    public async Task<QuotaReservation> ReserveAsync(Guid userId, long neededBytes, CancellationToken cancellationToken, long ownWaitingBytes = 0)
    {
        if (await LimitOfAsync(userId, cancellationToken).ConfigureAwait(false) is not { } limit)
        {
            return QuotaReservation.Unlimited;
        }

        var waiting = await WaitingAsync(userId, cancellationToken).ConfigureAwait(false) - ownWaitingBytes;
        var stored = await StoredAsync(userId, cancellationToken).ConfigureAwait(false);

        return cache.Reserve(userId, Math.Max(0, limit - stored) - waiting, neededBytes, ownWaitingBytes);
    }

    /// <summary>
    /// The same for one part of an upload, of which <paramref name="ownWaitingBytes"/> arrived already.
    /// <paramref name="replacedBytes"/> are those of the file it replaces.
    /// </summary>
    public async Task<QuotaReservation> ReservePartAsync(Guid userId, long neededBytes, long ownWaitingBytes, long replacedBytes, CancellationToken cancellationToken)
    {
        if (await LimitOfAsync(userId, cancellationToken).ConfigureAwait(false) is not { } limit)
        {
            return QuotaReservation.Unlimited;
        }

        var waiting = await WaitingAsync(userId, cancellationToken).ConfigureAwait(false) - ownWaitingBytes;
        var stored = await StoredAsync(userId, cancellationToken).ConfigureAwait(false);

        // An account over its limit has nothing left, rather than less than nothing: it may still replace a file by a smaller one.
        return cache.ReservePart(userId, Math.Max(0, limit - stored) - waiting + replacedBytes, neededBytes, ownWaitingBytes);
    }

    /// <summary>
    /// The same for an upload that begins and will arrive in parts. Those that wait will need <paramref name="pendingBytes"/> once
    /// whole: without them, the last one would arrive only to be refused.
    /// </summary>
    public async Task<QuotaReservation> ReserveWholeAsync(Guid userId, long neededBytes, long pendingBytes, long replacedBytes, CancellationToken cancellationToken)
    {
        if (await LimitOfAsync(userId, cancellationToken).ConfigureAwait(false) is not { } limit)
        {
            return QuotaReservation.Unlimited;
        }

        var stored = await StoredAsync(userId, cancellationToken).ConfigureAwait(false);
        return cache.ReserveWhole(userId, Math.Max(0, limit - stored) - pendingBytes + replacedBytes, neededBytes);
    }

    /// <summary>
    /// Holds <paramref name="neededBytes"/> with a reservation made earlier, measured against what the account uses now, and
    /// false when they do not fit. Asked just before a file takes its place: the file it replaces, or the usage, may have
    /// changed since the upload began.
    /// </summary>
    public async Task<bool> TryHoldAsync(Guid userId, QuotaReservation reservation, long neededBytes, CancellationToken cancellationToken)
    {
        if (await LimitOfAsync(userId, cancellationToken).ConfigureAwait(false) is not { } limit)
        {
            return true;
        }

        var waiting = await WaitingAsync(userId, cancellationToken).ConfigureAwait(false) - reservation.OwnWaitingBytes;
        var stored = await StoredAsync(userId, cancellationToken).ConfigureAwait(false);
        return reservation.TryHold(limit - waiting, stored, Math.Max(0, neededBytes));
    }

    /// <summary>
    /// Counts <paramref name="bytes"/> added to the storage of the account and ends what <paramref name="reservation"/> held for
    /// them. Called as soon as the files are in place.
    /// </summary>
    public void Added(Guid userId, QuotaReservation reservation, long bytes)
    {
        if (!reservation.TrySettle(bytes))
        {
            cache.Add(userId, bytes);
        }
    }

    /// <summary>Drops the cached usage after files left the account for good, so the next check measures it again.</summary>
    public void Forget(Guid userId) => cache.Forget(userId);

    private async Task<long> StoredAsync(Guid userId, CancellationToken cancellationToken) =>
        cache.TryGet(userId) ?? await MeasureAsync(userId, cancellationToken).ConfigureAwait(false);

    // Read each time rather than cached: these uploads last for days, and each part changes the sum.
    private Task<long> WaitingAsync(Guid userId, CancellationToken cancellationToken) =>
        database.PartialUploads.Where(upload => upload.OwnerId == userId).SumAsync(upload => upload.Received, cancellationToken);

    private async Task<long> MeasureAsync(Guid userId, CancellationToken cancellationToken)
    {
        var gate = cache.MeasureGateOf(userId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // A request that waited behind another measure of the same account takes its result.
            if (cache.TryGet(userId) is { } measured)
            {
                return measured;
            }

            var started = timeProvider.GetUtcNow();
            var home = await database.UserHomes.AsNoTracking()
                .Where(entry => entry.UserId == userId)
                .Join(database.StorageLocations, entry => entry.LocationId, location => location.Id, (entry, location) => new { location.RootPath, entry.Folder })
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            var homeBytes = home is null ? 0 : FolderSize.Measure(Path.Combine(home.RootPath, home.Folder), cancellationToken);
            var trashBytes = await database.TrashItems.Where(item => item.OwnerId == userId).SumAsync(item => item.Size, cancellationToken).ConfigureAwait(false);
            var versionBytes = await database.FileVersions.Where(version => version.OwnerId == userId).SumAsync(version => version.Size, cancellationToken).ConfigureAwait(false);
            var calendarBytes = await database.PimObjects
                .Where(item => database.PimCollections.Any(collection => collection.Id == item.CollectionId && collection.OwnerId == userId))
                .SumAsync(item => item.Size, cancellationToken)
                .ConfigureAwait(false);
            var total = homeBytes + trashBytes + versionBytes + calendarBytes;
            cache.Set(userId, total, started);
            return total;
        }
        finally
        {
            gate.Release();
        }
    }
}
