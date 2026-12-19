using Microsoft.Extensions.Options;

namespace Tidhold.Server.Security;

/// <summary>Lets one event of a kind through per client and per interval, with a bounded number of remembered clients.</summary>
internal sealed class SecurityEventThrottle(IOptions<SecurityLogOptions> options, TimeProvider timeProvider)
{
    private readonly Dictionary<string, DateTimeOffset> _lastWritten = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public bool ShouldWrite(string key)
    {
        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            if (_lastWritten.TryGetValue(key, out var last) && now - last < settings.EventInterval)
            {
                return false;
            }

            if (_lastWritten.Count >= settings.TrackedClients && !_lastWritten.ContainsKey(key))
            {
                RemoveExpired(now, settings.EventInterval);
            }

            // When every remembered client is still recent, the event is written without being remembered:
            // writing too much is safer than hiding an attacker from fail2ban.
            if (_lastWritten.Count < settings.TrackedClients || _lastWritten.ContainsKey(key))
            {
                _lastWritten[key] = now;
            }

            return true;
        }
    }

    private void RemoveExpired(DateTimeOffset now, TimeSpan interval)
    {
        foreach (var expired in _lastWritten.Where(entry => now - entry.Value >= interval).Select(entry => entry.Key).ToList())
        {
            _lastWritten.Remove(expired);
        }
    }
}
