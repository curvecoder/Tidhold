using AwesomeAssertions;
using Tidhold.Server.Accounts;

namespace Tidhold.Server.Tests;

public sealed class LockoutDurationTests
{
    private static readonly TimeSpan BaseDuration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Maximum = TimeSpan.FromDays(1);

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    public void For_WhenLockedAgain_DoublesTheDuration(int consecutiveLockouts, int expectedMinutes)
    {
        var duration = LockoutDuration.For(BaseDuration, Maximum, consecutiveLockouts);

        duration.Should().Be(TimeSpan.FromMinutes(expectedMinutes));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(64)]
    [InlineData(int.MaxValue)]
    public void For_WhenDoublingExceedsTheMaximum_ReturnsTheMaximum(int consecutiveLockouts)
    {
        var duration = LockoutDuration.For(BaseDuration, Maximum, consecutiveLockouts);

        duration.Should().Be(Maximum);
    }
}
