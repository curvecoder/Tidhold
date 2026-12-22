using Microsoft.Extensions.Options;

namespace Tidhold.Server.Passwords;

/// <summary>
/// Lets one warning per <see cref="PasswordStorageOptions.BusyWarningInterval"/> through when requests are answered 503
/// because every password hash computation stayed taken (ADR 0043). The refusals in between are counted and reported with
/// the next warning, so a flood of sign-ins does not write a line per request to a slow disk.
/// </summary>
internal sealed class BusyWarningThrottle(IOptions<PasswordStorageOptions> options, TimeProvider clock)
{
    private long _refused;
    private long _nextWarningTicks;

    /// <summary>
    /// Counts one refusal. Returns the number of refusals to report, this one included, when a warning is due, and
    /// <see langword="null"/> when the last warning is too recent.
    /// </summary>
    public long? Refuse()
    {
        // The refusal is counted before the clock is read: a thread that loses the race below leaves its count for the
        // next warning, so no refusal is ever lost.
        Interlocked.Increment(ref _refused);
        var now = clock.GetUtcNow().UtcTicks;
        var next = Volatile.Read(ref _nextWarningTicks);
        if (now < next)
        {
            return null;
        }

        // Only the thread that moves the deadline writes the warning.
        if (Interlocked.CompareExchange(ref _nextWarningTicks, now + options.Value.BusyWarningInterval.Ticks, next) != next)
        {
            return null;
        }

        var count = Interlocked.Exchange(ref _refused, 0);
        return count == 0 ? null : count;
    }
}
