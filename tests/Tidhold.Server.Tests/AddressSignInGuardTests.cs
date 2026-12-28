using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Accounts;

namespace Tidhold.Server.Tests;

public sealed class AddressSignInGuardTests
{
    private const string Address = "203.0.113.7";
    private static readonly TimeSpan BaseDuration = TimeSpan.FromMinutes(5);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void RecordFailure_WhenBelowTheLimit_DoesNotLock()
    {
        var guard = CreateGuard(maxFailures: 3);

        guard.RecordFailure(Address);
        guard.RecordFailure(Address);

        guard.RetryAfter(Address).Should().BeNull();
    }

    [Fact]
    public void RecordFailure_WhenADeviceRepeatsTheSameOldPassword_CountsItOnce()
    {
        var guard = CreateGuard(maxFailures: 3);

        for (var retry = 0; retry < 50; retry++)
        {
            guard.RecordFailure(Address, "ana:old-password").Should().BeFalse();
        }

        guard.RetryAfter(Address).Should().BeNull();
        guard.RecordFailure(Address, "ana:guess-1");
        guard.RecordFailure(Address, "ana:guess-2").Should().BeTrue("three different passwords are guesses");
    }

    [Fact]
    public void RecordFailure_WhenLimitIsReached_LocksForTheBaseDuration()
    {
        var guard = CreateGuard(maxFailures: 3);

        FailTimes(guard, Address, 3);

        guard.RetryAfter(Address).Should().Be(BaseDuration);
    }

    [Fact]
    public void RetryAfter_WhenLockHasExpired_ReturnsNullAndCountsFailuresFromZero()
    {
        var guard = CreateGuard(maxFailures: 3);
        FailTimes(guard, Address, 3);

        _clock.Advance(BaseDuration);
        FailTimes(guard, Address, 2);

        guard.RetryAfter(Address).Should().BeNull();
    }

    [Fact]
    public void RecordFailure_WhenLockedAgain_DoublesTheDuration()
    {
        var guard = CreateGuard(maxFailures: 3);
        FailTimes(guard, Address, 3);
        _clock.Advance(BaseDuration);

        FailTimes(guard, Address, 3);

        guard.RetryAfter(Address).Should().Be(BaseDuration * 2);
    }

    [Fact]
    public void RecordFailure_WhenQuietForTheMaximumDuration_StartsAgainFromTheBaseDuration()
    {
        var guard = CreateGuard(maxFailures: 3);
        FailTimes(guard, Address, 3);

        _clock.Advance(TimeSpan.FromDays(1));
        FailTimes(guard, Address, 3);

        guard.RetryAfter(Address).Should().Be(BaseDuration);
    }

    [Fact]
    public void RecordFailure_WhenAnotherAddressFails_DoesNotLockThisOne()
    {
        var guard = CreateGuard(maxFailures: 3);

        FailTimes(guard, "198.51.100.1", 3);

        guard.RetryAfter(Address).Should().BeNull();
    }

    [Fact]
    public void RecordFailure_WhenTrackedAddressesAreFull_StillLocksANewAddress()
    {
        var guard = CreateGuard(maxFailures: 2, trackedAddresses: 2);
        guard.RecordFailure("198.51.100.1");
        guard.RecordFailure("198.51.100.2");

        FailTimes(guard, Address, 2);

        guard.RetryAfter(Address).Should().Be(BaseDuration);
    }

    [Fact]
    public void RecordFailure_WhenTrackedAddressesAreFull_KeepsLockedAddressesLocked()
    {
        var guard = CreateGuard(maxFailures: 2, trackedAddresses: 2);
        FailTimes(guard, Address, 2);

        FailTimes(guard, "198.51.100.1", 1);
        FailTimes(guard, "198.51.100.2", 1);
        FailTimes(guard, "198.51.100.3", 1);

        guard.RetryAfter(Address).Should().Be(BaseDuration, "an attacker must not free a locked address by failing from many others");
    }

    private static void FailTimes(AddressSignInGuard guard, string address, int count)
    {
        for (var attempt = 0; attempt < count; attempt++)
        {
            guard.RecordFailure(address);
        }
    }

    private AddressSignInGuard CreateGuard(int maxFailures, int trackedAddresses = 100) =>
        new(Options.Create(new SignInProtectionOptions
        {
            AddressMaxFailures = maxFailures,
            AddressLockoutDuration = BaseDuration,
            MaximumLockoutDuration = TimeSpan.FromDays(1),
            TrackedAddresses = trackedAddresses,
        }), _clock);
}
