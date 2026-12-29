using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>How far apart the rounds are.</summary>
public sealed class RoundRestTests
{
    private readonly FakeTimeProvider _clock = new();

    [Theory]
    [InlineData(0.01, 2)]
    [InlineData(1, 10)]
    [InlineData(5, 50)]
    [InlineData(30, 60)]
    public void Next_AfterAComparison_RestsInProportionUpToTheLongest(double comparing, double expected)
    {
        var rest = Rest();
        rest.Begin(TimeSpan.FromSeconds(comparing));

        rest.Next(isWoken: true).TotalSeconds.Should().BeApproximately(expected, 0.001);
    }

    [Fact]
    public void Next_WhenChangesNeverStop_DoublesUpToTheLongest()
    {
        var rest = Rest();
        var waited = new List<double>();
        for (var round = 0; round < 40; round++)
        {
            rest.Begin(TimeSpan.Zero);
            var wait = rest.Next(isWoken: true);
            waited.Add(wait.TotalSeconds);
            _clock.Advance(wait);
        }

        waited.Take(7).Should().Equal(2, 4, 8, 16, 32, 60, 60);
        waited[^1].Should().Be(60);
    }

    [Fact]
    public void Next_AfterAQuietTime_WaitsOnlyForTheFileToSettle()
    {
        var rest = Rest();
        rest.Begin(TimeSpan.FromSeconds(1));
        _ = rest.Next(isWoken: true);
        rest.Begin(TimeSpan.FromSeconds(1));
        _clock.Advance(TimeSpan.FromSeconds(30));

        rest.Next(isWoken: true).TotalSeconds.Should().Be(2);
        rest.Next(isWoken: true).TotalSeconds.Should().Be(2, "the folder was quiet, so the rest no longer doubles");
    }

    [Fact]
    public void Next_WhenTheRestIsTurnedOff_WaitsOnlyForTheFileToSettle()
    {
        var rest = Rest(new SyncSettings { RestFactor = 0, MaximumRest = TimeSpan.Zero });
        rest.Begin(TimeSpan.FromSeconds(30));

        rest.Next(isWoken: true).TotalSeconds.Should().Be(2);
    }

    private RoundRest Rest(SyncSettings? settings = null) => new(settings ?? new SyncSettings(), (settings ?? new SyncSettings()).MaximumRest, _clock);
}
