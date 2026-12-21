using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Operations;

namespace Tidhold.Server.Tests;

public sealed class ErrorCounterTests
{
    [Fact]
    public void Count_WhenErrorsAreOlderThanTheWindow_LeavesThemOut()
    {
        var clock = new FakeTimeProvider();
        var counter = new ErrorCounter(clock, Options.Create(new NotificationOptions { ErrorWindow = TimeSpan.FromMinutes(10) }));
        using var provider = new ErrorCountingLoggerProvider(counter);
        var logger = provider.CreateLogger("Tidhold.Server.Files.FileEndpoints");

        logger.LogError("first");
        clock.Advance(TimeSpan.FromMinutes(11));
        logger.LogError("second");
        logger.LogCritical("third");
        logger.LogWarning("not an error");

        counter.Count.Should().Be(2);
    }

    [Fact]
    public void Count_WhenTheErrorComesFromTheNotifications_LeavesItOut()
    {
        var counter = new ErrorCounter(new FakeTimeProvider(), Options.Create(new NotificationOptions()));
        using var provider = new ErrorCountingLoggerProvider(counter);

        provider.CreateLogger(typeof(AlertDispatcher).FullName ?? string.Empty).LogError("ntfy is down");

        counter.Count.Should().Be(0);
    }
}
