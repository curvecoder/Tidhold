namespace Tidhold.Server.Blocking;

/// <summary>
/// Remembers when each address was locked out, to tell how many lockouts fall within the window of an automatic ban
/// (ADR 0039). Only the worker that reads the lockouts uses it, one at a time, so it holds no lock.
/// </summary>
internal sealed class LockoutCounter
{
    private readonly Dictionary<string, Queue<DateTimeOffset>> _lockouts = new(StringComparer.Ordinal);

    /// <summary>Records a lockout of <paramref name="address"/> and returns the lockouts it had within <paramref name="window"/>.</summary>
    public int Record(string address, DateTimeOffset now, TimeSpan window, int trackedAddresses)
    {
        if (!_lockouts.TryGetValue(address, out var times))
        {
            MakeRoom(now - window, trackedAddresses);
            times = new Queue<DateTimeOffset>();
            _lockouts[address] = times;
        }

        while (times.TryPeek(out var oldest) && oldest < now - window)
        {
            times.Dequeue();
        }

        times.Enqueue(now);
        return times.Count;
    }

    /// <summary>Forgets an address once it is banned, so that its count starts again if it comes back after the ban.</summary>
    public void Forget(string address) => _lockouts.Remove(address);

    // Addresses whose last lockout left the window no longer count. If the memory is still full, the address locked out
    // longest ago is forgotten: an attacker spreading over many addresses gains nothing, since each one starts from zero.
    private void MakeRoom(DateTimeOffset windowStart, int trackedAddresses)
    {
        if (_lockouts.Count < trackedAddresses)
        {
            return;
        }

        foreach (var stale in _lockouts.Where(entry => entry.Value.Last() < windowStart).Select(entry => entry.Key).ToList())
        {
            _lockouts.Remove(stale);
        }

        if (_lockouts.Count >= trackedAddresses)
        {
            _lockouts.Remove(_lockouts.MinBy(entry => entry.Value.Last()).Key);
        }
    }
}
