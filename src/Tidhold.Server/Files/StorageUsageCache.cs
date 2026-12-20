using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Files;

/// <summary>
/// Measured usage of each account, raised by the uploads it accepts and never lowered by deletes, so that a cached value is
/// never below the real one, and the bytes that running uploads hold against the quota (ADR 0021).
/// </summary>
internal sealed class StorageUsageCache(TimeProvider timeProvider, IOptions<QuotaOptions> options)
{
    private readonly ConcurrentDictionary<Guid, Usage> _usages = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _measures = new();
    private readonly Lock _reservationGate = new();
    private readonly Dictionary<Guid, long> _reserved = [];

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

    /// <summary>Adds <paramref name="bytes"/> to a cached usage; nothing when none is cached, since the next read measures.</summary>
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
    public QuotaReservation Reserve(Guid userId, long availableBytes, long bytes)
    {
        lock (_reservationGate)
        {
            var remaining = Math.Max(0, availableBytes - _reserved.GetValueOrDefault(userId));
            var held = Math.Clamp(bytes, 0, remaining);
            _reserved[userId] = _reserved.GetValueOrDefault(userId) + held;
            return new QuotaReservation(remaining, () => Release(userId, held));
        }
    }

    private void Release(Guid userId, long bytes)
    {
        lock (_reservationGate)
        {
            var left = _reserved.GetValueOrDefault(userId) - bytes;
            if (left > 0)
            {
                _reserved[userId] = left;
            }
            else
            {
                _reserved.Remove(userId);
            }
        }
    }

    private sealed record Usage(long Bytes, DateTimeOffset MeasuredAt, DateTimeOffset ChangedAt);
}

/// <summary>Bytes an upload holds against its owner's quota until it ends.</summary>
internal sealed class QuotaReservation(long remainingBytes, Action release) : IDisposable
{
    private int _released;

    /// <summary>A reservation for an account without limit.</summary>
    public static QuotaReservation Unlimited { get; } = new(long.MaxValue, () => { });

    /// <summary>Bytes the upload may write.</summary>
    public long RemainingBytes { get; } = remainingBytes;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _released, 1) == 0)
        {
            release();
        }
    }
}
