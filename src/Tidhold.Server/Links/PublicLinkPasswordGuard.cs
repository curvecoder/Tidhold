using Microsoft.Extensions.Options;

namespace Tidhold.Server.Links;

/// <summary>
/// Counts wrong passwords per link in memory, whatever addresses they come from, and makes a link refuse passwords for a while
/// after too many (ADR 0010): the address lock alone does not stop guessing spread over many addresses.
/// </summary>
internal sealed class PublicLinkPasswordGuard(IOptions<PublicLinksOptions> options, TimeProvider clock)
{
    private readonly Dictionary<Guid, LinkRecord> _records = [];
    private readonly Lock _gate = new();

    /// <summary>
    /// Time left before the link accepts passwords again, or null. A link the guard cannot count, because every tracked link is
    /// busy, waits until one goes quiet: left uncounted, its guesses would only meet the address lock.
    /// </summary>
    public TimeSpan? RetryAfter(Guid linkId)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (_records.TryGetValue(linkId, out var record))
            {
                return record.LockedUntil > now ? record.LockedUntil - now : null;
            }

            return MakeRoom(now, settings) ? null : _records.Values.Min(busy => QuietAt(busy, settings)) - now;
        }
    }

    public void RecordFailure(Guid linkId)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (!_records.TryGetValue(linkId, out var record) || IsQuiet(record, now, settings))
            {
                if (!MakeRoom(now, settings))
                {
                    // Every tracked link is busy: this one is not counted, and RetryAfter refuses its passwords until one goes quiet.
                    return;
                }

                record = new LinkRecord { FirstFailure = now };
                _records[linkId] = record;
            }

            record.Failures++;
            if (record.Failures >= settings.UnlockMaxFailures)
            {
                record.LockedUntil = now + settings.UnlockLockoutDuration;
                record.Failures = 0;
                record.FirstFailure = now;
            }
        }
    }

    private bool MakeRoom(DateTimeOffset now, PublicLinksOptions settings)
    {
        if (_records.Count < settings.TrackedLinks)
        {
            return true;
        }

        foreach (var quiet in _records.Where(entry => IsQuiet(entry.Value, now, settings)).Select(entry => entry.Key).ToList())
        {
            _records.Remove(quiet);
        }

        return _records.Count < settings.TrackedLinks;
    }

    private static bool IsQuiet(LinkRecord record, DateTimeOffset now, PublicLinksOptions settings) => QuietAt(record, settings) <= now;

    // A lockout restarts the count at the same instant, so the record goes quiet when its lockout ends as well.
    private static DateTimeOffset QuietAt(LinkRecord record, PublicLinksOptions settings) => record.FirstFailure + settings.UnlockLockoutDuration;

    private sealed class LinkRecord
    {
        public int Failures { get; set; }

        public DateTimeOffset FirstFailure { get; set; }

        public DateTimeOffset LockedUntil { get; set; }
    }
}
