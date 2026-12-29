namespace Tidhold.Sync.Rounds;

/// <summary>
/// How long the synchronisation rests between two rounds (ADR 0071): in proportion to what the last comparison took, and
/// longer while changes never stop.
/// </summary>
/// <param name="settings">Gives the shortest rest, and how it grows.</param>
/// <param name="longest">Longest rest.</param>
/// <param name="clock">Clock of the rests.</param>
internal sealed class RoundRest(SyncSettings settings, TimeSpan longest, TimeProvider clock)
{
    // More would change nothing: the longest rest is reached long before.
    private const int MaximumInARow = 10;

    private TimeSpan _rest = settings.SettleTime;
    private int _inARow;
    private long _since = clock.GetTimestamp();

    /// <summary>Notes the end of a round.</summary>
    /// <param name="comparing">Time the comparison took, without the transfers.</param>
    public void Begin(TimeSpan comparing)
    {
        _since = clock.GetTimestamp();
        _rest = Limit(comparing * settings.RestFactor);
    }

    /// <summary>Time to wait from now on before the next round.</summary>
    /// <param name="isWoken">Whether a change came, rather than the round itself asking for another one.</param>
    public TimeSpan Next(bool isWoken)
    {
        var elapsed = clock.GetElapsedTime(_since);
        if (!isWoken)
        {
            return Longest(_rest - elapsed, settings.SettleTime);
        }

        // A change during the rest: the folder is still busy. After it, the folder was quiet for a while.
        var isBusy = elapsed < Doubled();
        var left = Longest(Doubled() - elapsed, settings.SettleTime);
        _inARow = isBusy ? Math.Min(_inARow + 1, MaximumInARow) : 0;
        return left;
    }

    private TimeSpan Doubled() => Limit(_rest * Math.Pow(2, _inARow));

    // The time a file must stay unchanged always counts, even above the longest rest.
    private TimeSpan Limit(TimeSpan rest) => Longest(settings.SettleTime, rest < longest ? rest : longest);

    private static TimeSpan Longest(TimeSpan one, TimeSpan other) => one > other ? one : other;
}
