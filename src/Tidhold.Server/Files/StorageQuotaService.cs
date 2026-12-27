using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>
/// Storage limit of each account and what it uses: the home, the trash, the versions of files and the events, tasks and cards
/// of its calendars and address books together (ADRs 0021, 0028, 0045).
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

    public async Task<long> UsageOfAsync(Guid userId, CancellationToken cancellationToken) =>
        cache.TryGet(userId) ?? await MeasureAsync(userId, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Holds <paramref name="neededBytes"/> of what the account <paramref name="userId"/> has left for one upload, so that uploads
    /// running at once cannot each use the same room. Dispose the reservation when the upload ends.
    /// </summary>
    public async Task<QuotaReservation> ReserveAsync(Guid userId, long neededBytes, CancellationToken cancellationToken)
    {
        if (await LimitOfAsync(userId, cancellationToken).ConfigureAwait(false) is not { } limit)
        {
            return QuotaReservation.Unlimited;
        }

        var used = await UsageOfAsync(userId, cancellationToken).ConfigureAwait(false);
        return cache.Reserve(userId, limit - used, neededBytes);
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

        var used = await UsageOfAsync(userId, cancellationToken).ConfigureAwait(false);
        return reservation.TryHold(limit, used, Math.Max(0, neededBytes));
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
