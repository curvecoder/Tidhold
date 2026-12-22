using Microsoft.Extensions.Options;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Counts failed sign-ins per client address in memory and locks an address that fails too often, whatever accounts it tries,
/// so guessing is slowed even when fail2ban is not installed.
/// </summary>
internal sealed class AddressSignInGuard(IOptions<SignInProtectionOptions> options, TimeProvider timeProvider)
{
    private readonly Dictionary<string, AddressRecord> _records = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>Time left before the address may try again, or null when it is not locked.</summary>
    public TimeSpan? RetryAfter(string address)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            return _records.TryGetValue(address, out var record) && record.LockedUntil > now ? record.LockedUntil - now : null;
        }
    }

    /// <summary>Counts a failure of the address.</summary>
    /// <returns>True when this failure locked the address, which an automatic ban counts (ADR 0039).</returns>
    public bool RecordFailure(string address)
    {
        var settings = options.Value;
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            var record = FindOrTrack(address, now, settings);
            if (record is null || record.LockedUntil > now)
            {
                return false;
            }

            record.LastFailure = now;
            record.Failures++;
            if (record.Failures < settings.AddressMaxFailures)
            {
                return false;
            }

            record.Failures = 0;
            record.Lockouts++;
            record.LockedUntil = now + LockoutDuration.For(settings.AddressLockoutDuration, settings.MaximumLockoutDuration, record.Lockouts);
            return true;
        }
    }

    private AddressRecord? FindOrTrack(string address, DateTimeOffset now, SignInProtectionOptions settings)
    {
        if (_records.TryGetValue(address, out var record) && !IsQuiet(record, now, settings))
        {
            return record;
        }

        _records.Remove(address);
        if (_records.Count >= settings.TrackedAddresses)
        {
            MakeRoom(now, settings);
        }

        // When every tracked address is locked, a new one is not tracked: freeing a locked address would let an attacker
        // unlock it by failing from many others, and fail2ban still sees the failures in the security log.
        if (_records.Count >= settings.TrackedAddresses)
        {
            return null;
        }

        record = new AddressRecord();
        _records[address] = record;
        return record;
    }

    private void MakeRoom(DateTimeOffset now, SignInProtectionOptions settings)
    {
        foreach (var quiet in _records.Where(entry => IsQuiet(entry.Value, now, settings)).Select(entry => entry.Key).ToList())
        {
            _records.Remove(quiet);
        }

        if (_records.Count < settings.TrackedAddresses)
        {
            return;
        }

        var oldestUnlocked = _records.Where(entry => entry.Value.LockedUntil <= now)
            .OrderBy(entry => entry.Value.LastFailure)
            .Select(entry => entry.Key)
            .FirstOrDefault();
        if (oldestUnlocked is not null)
        {
            _records.Remove(oldestUnlocked);
        }
    }

    // An address that has not failed for the longest lockout is forgotten, so an old lockout no longer doubles the next one.
    private static bool IsQuiet(AddressRecord record, DateTimeOffset now, SignInProtectionOptions settings) =>
        record.LockedUntil <= now && now - record.LastFailure >= settings.MaximumLockoutDuration;

    private sealed class AddressRecord
    {
        public int Failures { get; set; }

        public int Lockouts { get; set; }

        public DateTimeOffset LockedUntil { get; set; } = DateTimeOffset.MinValue;

        public DateTimeOffset LastFailure { get; set; }
    }
}
