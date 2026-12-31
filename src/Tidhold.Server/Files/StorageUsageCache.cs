using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Files;

/// <summary>
/// Measured usage of each account, raised by the uploads it accepts and lowered only by a deletion that knows its
/// exact size, so that a cached value is not below the real one, and the bytes that running uploads hold against the quota (ADR 0021).
/// </summary>
internal sealed class StorageUsageCache(TimeProvider timeProvider, IOptions<QuotaOptions> options)
{
    private readonly ConcurrentDictionary<Guid, Usage> _usages = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _measures = new();
    private readonly Lock _reservationGate = new();
    private readonly Dictionary<Guid, long> _reserved = [];

    // Those of the parts that arrive now, which are in the others too.
    private readonly Dictionary<Guid, long> _reservedParts = [];

    /// <summary>The cached usage of <paramref name="userId"/>, or null when there is none or it expired.</summary>
    public long? TryGet(Guid userId) =>
        _usages.TryGetValue(userId, out var usage) && timeProvider.GetUtcNow() - usage.MeasuredAt < options.Value.UsageCacheDuration
            ? usage.Bytes
            : null;

    /// <summary>
    /// Keeps a usage measured from <paramref name="measureStartedAt"/>, unless an upload added bytes after that moment: the walk
    /// may have missed its file, and the cached value with the upload is the higher one.
    /// </summary>
    public void Set(Guid userId, long bytes, DateTimeOffset measureStartedAt) =>
        _usages.AddOrUpdate(
            userId,
            _ => new Usage(bytes, measureStartedAt, measureStartedAt),
            (_, current) => current.ChangedAt > measureStartedAt ? current : new Usage(bytes, measureStartedAt, measureStartedAt));

    /// <summary>Adds <paramref name="bytes"/> to a cached usage. Nothing when none is cached, since the next read measures.</summary>
    public void Add(Guid userId, long bytes)
    {
        var now = timeProvider.GetUtcNow();
        while (_usages.TryGetValue(userId, out var current)
            && !_usages.TryUpdate(userId, current with { Bytes = current.Bytes + bytes, ChangedAt = now }, current))
        {
            // Another upload of the same account changed the value meanwhile: read it again and add on top of it.
        }
    }

    public void Forget(Guid userId) => _usages.TryRemove(userId, out _);

    /// <summary>
    /// The gate one account's measure runs behind: walking a large home several times at once would only load the disk.
    /// </summary>
    public SemaphoreSlim MeasureGateOf(Guid userId) => _measures.GetOrAdd(userId, _ => new SemaphoreSlim(1, 1));

    /// <summary>
    /// Holds up to <paramref name="bytes"/> of the <paramref name="availableBytes"/> the account has left, for one upload. The
    /// reservation tells how much that upload may write: what is left once the other running uploads hold theirs.
    /// </summary>
    public QuotaReservation Reserve(Guid userId, long availableBytes, long bytes, long ownWaitingBytes = 0)
    {
        lock (_reservationGate)
        {
            var remaining = Math.Max(0, availableBytes - _reserved.GetValueOrDefault(userId));
            return new QuotaReservation(this, userId, remaining, Hold(userId, bytes, remaining), ownWaitingBytes);
        }
    }

    /// <summary>The same for one part of an upload.</summary>
    public QuotaReservation ReservePart(Guid userId, long availableBytes, long bytes, long ownWaitingBytes)
    {
        lock (_reservationGate)
        {
            var remaining = Math.Max(0, availableBytes - _reserved.GetValueOrDefault(userId));
            var held = Hold(userId, bytes, remaining);
            _reservedParts[userId] = _reservedParts.GetValueOrDefault(userId) + held;
            return new QuotaReservation(this, userId, remaining, held, ownWaitingBytes, isPart: true);
        }
    }

    /// <summary>
    /// The same for an upload that will arrive in parts. <paramref name="availableBytes"/> is without the whole size of those that
    /// wait: the parts of them that arrive now are in it, and are not taken off a second time.
    /// </summary>
    public QuotaReservation ReserveWhole(Guid userId, long availableBytes, long bytes)
    {
        lock (_reservationGate)
        {
            var remaining = Math.Max(0, availableBytes - _reserved.GetValueOrDefault(userId) + _reservedParts.GetValueOrDefault(userId));
            return new QuotaReservation(this, userId, remaining, Hold(userId, bytes, remaining), 0);
        }
    }

    private long Hold(Guid userId, long bytes, long remaining)
    {
        var held = Math.Clamp(bytes, 0, remaining);
        _reserved[userId] = _reserved.GetValueOrDefault(userId) + held;
        return held;
    }

    /// <summary>
    /// Holds <paramref name="bytes"/> in place of the <paramref name="held"/> bytes of one reservation, and false when they do
    /// not fit under <paramref name="limit"/> beside the other running uploads. The reservation is then as it was.
    /// <paramref name="usedBytes"/> serves only when no usage is cached any more: another upload may just have raised it.
    /// </summary>
    internal bool TryResize(Guid userId, long limit, long usedBytes, long held, long bytes)
    {
        lock (_reservationGate)
        {
            // Nothing more is asked for: an account already over its limit may still replace a file by a smaller one.
            var others = _reserved.GetValueOrDefault(userId) - held;
            if (bytes > 0 && bytes > limit - (TryGet(userId) ?? usedBytes) - others)
            {
                return false;
            }

            _reserved[userId] = others + bytes;
            return true;
        }
    }

    /// <summary>
    /// Counts <paramref name="added"/> bytes in the usage in place of the <paramref name="held"/> bytes that waited for them, in
    /// one step: another upload never sees them in both, nor in neither.
    /// </summary>
    internal void Settle(Guid userId, long held, long added)
    {
        lock (_reservationGate)
        {
            Add(userId, added);
            Release(userId, held);
        }
    }

    internal void Release(Guid userId, long bytes, bool isPart = false)
    {
        lock (_reservationGate)
        {
            Release(_reserved, userId, bytes);
            if (isPart)
            {
                Release(_reservedParts, userId, bytes);
            }
        }
    }

    private static void Release(Dictionary<Guid, long> held, Guid userId, long bytes)
    {
        var left = held.GetValueOrDefault(userId) - bytes;
        if (left > 0)
        {
            held[userId] = left;
        }
        else
        {
            held.Remove(userId);
        }
    }

    private sealed record Usage(long Bytes, DateTimeOffset MeasuredAt, DateTimeOffset ChangedAt);
}

/// <summary>Bytes an upload holds against its owner's quota until it ends.</summary>
internal sealed class QuotaReservation(StorageUsageCache? cache, Guid userId, long remainingBytes, long heldBytes, long ownWaitingBytes, bool isPart = false) : IDisposable
{
    private long _held = heldBytes;
    private int _released;

    /// <summary>A reservation for an account without limit.</summary>
    public static QuotaReservation Unlimited { get; } = new(null, Guid.Empty, long.MaxValue, 0, 0);

    /// <summary>Bytes the upload may write.</summary>
    public long RemainingBytes { get; } = remainingBytes;

    /// <summary>Bytes of this upload that arrived in parts, already counted with those that wait.</summary>
    public long OwnWaitingBytes { get; } = ownWaitingBytes;

    /// <summary>
    /// Holds <paramref name="bytes"/> from now on, when they fit under <paramref name="limit"/>, or leaves the reservation as it
    /// is and returns false. Called by the one request that owns the reservation.
    /// </summary>
    public bool TryHold(long limit, long usedBytes, long bytes)
    {
        if (cache is null)
        {
            return true;
        }

        if (!cache.TryResize(userId, limit, usedBytes, _held, bytes))
        {
            return false;
        }

        _held = bytes;
        return true;
    }

    /// <summary>Counts what the upload added to the storage, and holds nothing any more. False for an account that had no limit.</summary>
    public bool TrySettle(long addedBytes)
    {
        if (cache is null)
        {
            return false;
        }

        cache.Settle(userId, _held, addedBytes);
        _held = 0;
        return true;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _released, 1) == 0)
        {
            cache?.Release(userId, _held, isPart);
        }
    }
}
