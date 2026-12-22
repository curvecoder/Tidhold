using AwesomeAssertions;
using Tidhold.Server.Blocking;

namespace Tidhold.Server.Tests;

public sealed class AutomaticBanLimitTests
{
    [Fact]
    public void Reached_WhenTheLimitIsHitTwiceInARow_AsksToReportItOnce()
    {
        var limit = new AutomaticBanLimit();

        var first = limit.Reached(BanOutcome.QuotaReached);
        var second = limit.Reached(BanOutcome.QuotaReached);

        first.Should().BeTrue();
        second.Should().BeFalse();
    }

    [Fact]
    public void Reached_WhenABanWasWrittenSince_AsksToReportItAgain()
    {
        var limit = new AutomaticBanLimit();
        limit.Reached(BanOutcome.QuotaReached);
        limit.Reached(BanOutcome.Banned);

        var again = limit.Reached(BanOutcome.QuotaReached);

        again.Should().BeTrue();
    }

    [Theory]
    [InlineData(nameof(BanOutcome.Banned))]
    [InlineData(nameof(BanOutcome.NotWritten))]
    public void Reached_WhenTheOutcomeIsNotTheLimit_AsksNothing(string outcome)
    {
        var limit = new AutomaticBanLimit();

        limit.Reached(Enum.Parse<BanOutcome>(outcome)).Should().BeFalse();
    }
}
