using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Counts failed sign-ins per client address in memory and locks an address that fails too often, whatever accounts it tries,
/// so guessing is slowed even when fail2ban is not installed.
/// </summary>
internal sealed class AddressSignInGuard(IOptions<SignInProtectionOptions> options, TimeProvider timeProvider)
{
    /// <summary>For how many lockouts the credentials already tried are remembered, which bounds the memory of one address.</summary>
    private const int RememberedLockouts = 10;

    private readonly Dictionary<string, AddressRecord> _records = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    // Keeps no password in memory, even a wrong one: it is often another account's.
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(HMACSHA256.HashSizeInBytes);

    /// <summary>Time left before the address may try again, or null when it is not locked.</summary>
    public TimeSpan? RetryAfter(string address)
    {
        var now = timeProvider.GetUtcNow();
        lock (_gate)
        {
            return _records.TryGetValue(address, out var record) && record.LockedUntil > now ? record.LockedUntil - now : null;
        }
    }

    /// <summary>Whether the address already failed with this credential, which then tells nothing new.</summary>
    public bool HasTried(string address, string credential)
    {
        lock (_gate)
        {
            return _records.TryGetValue(address, out var record) && record.Tried.Contains(Fingerprint(credential));
        }
    }

    /// <summary>
    /// Counts a failure of the address. The same wrong <paramref name="credential"/> counts once: a phone or a synchronisation
    /// program tries again and again with an app password that was just revoked, and the whole household behind the address
    /// would end up banned. Someone who guesses sends a different one each time.
    /// </summary>
    /// <returns>True when this failure locked the address, which an automatic ban counts (ADR 0039).</returns>
    public bool RecordFailure(string address, string? credential = null)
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

            if (credential is not null && !record.Tried.Add(Fingerprint(credential)))
            {
                return false;
            }

            if (record.Tried.Count > settings.AddressMaxFailures * RememberedLockouts)
            {
                record.Tried.Clear();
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

    private string Fingerprint(string credential) => Convert.ToBase64String(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(credential)));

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
        public HashSet<string> Tried { get; } = new(StringComparer.Ordinal);

        public int Failures { get; set; }

        public int Lockouts { get; set; }

        public DateTimeOffset LockedUntil { get; set; } = DateTimeOffset.MinValue;

        public DateTimeOffset LastFailure { get; set; }
    }
}
