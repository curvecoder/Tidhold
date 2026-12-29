namespace Tidhold.Sync.Rounds;

/// <summary>
/// Holds back a file that never stops changing, such as a journal: sent at each change, it would keep the computer and the
/// connection busy. The other files do not wait for it.
/// </summary>
internal sealed class UploadRest(SyncSettings settings, TimeProvider clock)
{
    private readonly Dictionary<string, (long EndedAt, TimeSpan Pause)> _sent = new(StringComparer.Ordinal);

    /// <summary>How long a file still waits, or zero when it may be sent.</summary>
    public TimeSpan LeftFor(string path)
    {
        if (!_sent.TryGetValue(path, out var last))
        {
            return TimeSpan.Zero;
        }

        var left = last.Pause - clock.GetElapsedTime(last.EndedAt);
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>Notes that a file was just sent. It waits twice as long each time it changes again soon after.</summary>
    /// <param name="path">Path of the file.</param>
    /// <param name="took">Time the upload took.</param>
    public void Note(string path, TimeSpan took)
    {
        foreach (var (old, _) in _sent.Where(sent => IsForgotten(sent.Value)).ToList())
        {
            _sent.Remove(old);
        }

        var rest = took * settings.RestFactor;
        rest = rest > settings.SettleTime ? rest : settings.SettleTime;
        if (_sent.TryGetValue(path, out var last) && last.Pause * 2 > rest)
        {
            rest = last.Pause * 2;
        }

        _sent[path] = (clock.GetTimestamp(), rest < settings.MaximumRest ? rest : settings.MaximumRest);
    }

    // Quiet for as long again as it had to wait: its next change is a new one.
    private bool IsForgotten((long EndedAt, TimeSpan Pause) sent) => clock.GetElapsedTime(sent.EndedAt) > sent.Pause * 2;
}
