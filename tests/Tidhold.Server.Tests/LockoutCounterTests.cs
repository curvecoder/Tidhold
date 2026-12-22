using AwesomeAssertions;
using Tidhold.Server.Blocking;

namespace Tidhold.Server.Tests;

public sealed class LockoutCounterTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 22, 8, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Window = TimeSpan.FromHours(24);

    [Fact]
    public void Record_WhenTheLockoutsFallInsideTheWindow_CountsEachOne()
    {
        var counter = new LockoutCounter();

        counter.Record("203.0.113.9", Start, Window, trackedAddresses: 10);
        counter.Record("203.0.113.9", Start.AddHours(1), Window, trackedAddresses: 10);
        var count = counter.Record("203.0.113.9", Start.AddHours(2), Window, trackedAddresses: 10);

        count.Should().Be(3);
    }

    [Fact]
    public void Record_WhenALockoutIsOlderThanTheWindow_LeavesItOut()
    {
        var counter = new LockoutCounter();

        counter.Record("203.0.113.9", Start, Window, trackedAddresses: 10);
        var count = counter.Record("203.0.113.9", Start + Window + TimeSpan.FromSeconds(1), Window, trackedAddresses: 10);

        count.Should().Be(1);
    }

    [Fact]
    public void Record_WhenAnotherAddressIsLockedOut_CountsItApart()
    {
        var counter = new LockoutCounter();

        counter.Record("203.0.113.9", Start, Window, trackedAddresses: 10);
        var count = counter.Record("198.51.100.7", Start, Window, trackedAddresses: 10);

        count.Should().Be(1);
    }

    [Fact]
    public void Record_WhenTheTrackedAddressesAreFull_ForgetsTheOneLockedOutLongestAgo()
    {
        var counter = new LockoutCounter();
        counter.Record("203.0.113.1", Start, Window, trackedAddresses: 2);
        counter.Record("203.0.113.2", Start.AddMinutes(1), Window, trackedAddresses: 2);

        counter.Record("203.0.113.3", Start.AddMinutes(2), Window, trackedAddresses: 2);
        var first = counter.Record("203.0.113.1", Start.AddMinutes(3), Window, trackedAddresses: 2);

        first.Should().Be(1, "the oldest address made room for the third one");
    }

    [Fact]
    public void Forget_WhenTheAddressWasBanned_StartsItsCountAgain()
    {
        var counter = new LockoutCounter();
        counter.Record("203.0.113.9", Start, Window, trackedAddresses: 10);

        counter.Forget("203.0.113.9");
        var count = counter.Record("203.0.113.9", Start.AddMinutes(1), Window, trackedAddresses: 10);

        count.Should().Be(1);
    }
}
