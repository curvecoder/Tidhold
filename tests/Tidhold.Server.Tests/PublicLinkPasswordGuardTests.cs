using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Links;

namespace Tidhold.Server.Tests;

/// <summary>The count of wrong passwords per link, kept in memory for a bounded number of links (ADR 0010).</summary>
public sealed class PublicLinkPasswordGuardTests
{
    private static readonly TimeSpan Lockout = TimeSpan.FromMinutes(15);

    [Fact]
    public void RecordFailure_WhenTheLinkReachesTheLimit_RefusesPasswordsForTheLockout()
    {
        var (guard, _) = Guard(trackedLinks: 10);
        var link = Guid.NewGuid();

        for (var attempt = 0; attempt < 3; attempt++)
        {
            guard.RecordFailure(link);
        }

        guard.RetryAfter(link).Should().Be(Lockout);
    }

    [Fact]
    public void RecordFailure_WhenTheLinkIsBelowTheLimit_StillAcceptsPasswords()
    {
        var (guard, _) = Guard(trackedLinks: 10);
        var link = Guid.NewGuid();

        guard.RecordFailure(link);
        guard.RecordFailure(link);

        guard.RetryAfter(link).Should().BeNull();
    }

    [Fact]
    public void RetryAfter_WhenTheLockoutEndsThisInstant_AcceptsPasswords()
    {
        var (guard, clock) = Guard(trackedLinks: 10);
        var link = Guid.NewGuid();
        for (var attempt = 0; attempt < 3; attempt++)
        {
            guard.RecordFailure(link);
        }

        clock.Advance(Lockout);

        guard.RetryAfter(link).Should().BeNull();
    }

    [Fact]
    public void RetryAfter_WhenEveryTrackedLinkIsBusy_RefusesALinkThatCannotBeCounted()
    {
        // Filling the tracker with failures on other links must not leave the guesses on one more link uncounted.
        var (guard, clock) = Guard(trackedLinks: 2);
        guard.RecordFailure(Guid.NewGuid());
        clock.Advance(TimeSpan.FromMinutes(5));
        guard.RecordFailure(Guid.NewGuid());
        var target = Guid.NewGuid();

        guard.RecordFailure(target);

        guard.RetryAfter(target).Should().Be(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void RetryAfter_WhenTheBusyLinksWentQuiet_AcceptsPasswordsAgain()
    {
        var (guard, clock) = Guard(trackedLinks: 1);
        guard.RecordFailure(Guid.NewGuid());
        var target = Guid.NewGuid();
        guard.RecordFailure(target);

        clock.Advance(Lockout);

        guard.RetryAfter(target).Should().BeNull();
    }

    private static (PublicLinkPasswordGuard Guard, FakeTimeProvider Clock) Guard(int trackedLinks)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 24, 8, 0, 0, TimeSpan.Zero));
        var options = Options.Create(new PublicLinksOptions { TrackedLinks = trackedLinks, UnlockMaxFailures = 3, UnlockLockoutDuration = Lockout });
        return (new PublicLinkPasswordGuard(options, clock), clock);
    }
}
