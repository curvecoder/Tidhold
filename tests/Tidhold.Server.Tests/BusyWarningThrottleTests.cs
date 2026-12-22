using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Tests;

/// <summary>Limits the warnings written while sign-ins are answered 503, so that a flood does not fill the journal (ADR 0043).</summary>
public sealed class BusyWarningThrottleTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    [Fact]
    public void Refuse_WhenItIsTheFirstRefusal_ReportsOne()
    {
        var (throttle, _) = Throttle();

        throttle.Refuse().Should().Be(1);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(59)]
    public void Refuse_WhenTheLastWarningIsYoungerThanTheInterval_ReportsNothing(int secondsLater)
    {
        var (throttle, clock) = Throttle();
        throttle.Refuse();

        clock.Advance(TimeSpan.FromSeconds(secondsLater));

        throttle.Refuse().Should().BeNull();
    }

    [Fact]
    public void Refuse_WhenTheIntervalHasPassed_ReportsTheRefusalsSinceTheLastWarning()
    {
        var (throttle, clock) = Throttle();
        throttle.Refuse();
        throttle.Refuse();
        clock.Advance(TimeSpan.FromSeconds(30));
        throttle.Refuse();

        clock.Advance(Interval);

        throttle.Refuse().Should().Be(3);
    }

    [Fact]
    public void Refuse_WhenAWarningFollowsAnother_StartsCountingFromZero()
    {
        var (throttle, clock) = Throttle();
        throttle.Refuse();
        throttle.Refuse();
        clock.Advance(Interval);
        throttle.Refuse();

        clock.Advance(Interval);

        throttle.Refuse().Should().Be(1);
    }

    [Fact]
    public void Refuse_WhenAQuietIntervalPassed_ReportsAtOnce()
    {
        var (throttle, clock) = Throttle();
        throttle.Refuse();

        clock.Advance(TimeSpan.FromHours(3));

        throttle.Refuse().Should().Be(1);
    }

    [Fact]
    public async Task Refuse_WhenManyThreadsRefuseAtOnce_ReportsEveryRefusalExactlyOnce()
    {
        const int threads = 16;
        const int refusalsPerThread = 5_000;
        var (throttle, clock) = Throttle();
        var reported = 0L;

        await Task.WhenAll(Enumerable.Range(0, threads).Select(_ => Task.Run(() =>
        {
            for (var index = 0; index < refusalsPerThread; index++)
            {
                if (throttle.Refuse() is { } count)
                {
                    Interlocked.Add(ref reported, count);
                }
            }
        }, TestContext.Current.CancellationToken)));
        clock.Advance(Interval);
        reported += throttle.Refuse() ?? 0;

        reported.Should().Be((threads * refusalsPerThread) + 1);
    }

    private static (BusyWarningThrottle Throttle, FakeTimeProvider Clock) Throttle()
    {
        var clock = new FakeTimeProvider();
        var options = Options.Create(new PasswordStorageOptions { BusyWarningInterval = Interval });
        return (new BusyWarningThrottle(options, clock), clock);
    }
}
