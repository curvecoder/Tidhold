using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>Usage kept per account between measures, and the bytes that running uploads hold (ADR 0021).</summary>
public sealed class StorageUsageCacheTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void Reserve_WhenAnotherUploadHoldsTheRoom_GivesOnlyWhatIsLeft()
    {
        var cache = Cache();
        var owner = Guid.NewGuid();
        using var first = cache.Reserve(owner, availableBytes: 10, bytes: 8);

        using var second = cache.Reserve(owner, availableBytes: 10, bytes: 8);

        first.RemainingBytes.Should().Be(10);
        second.RemainingBytes.Should().Be(2);
    }

    [Fact]
    public void Reserve_WhenTheOtherUploadEnded_GivesTheRoomBack()
    {
        var cache = Cache();
        var owner = Guid.NewGuid();
        cache.Reserve(owner, availableBytes: 10, bytes: 8).Dispose();

        using var next = cache.Reserve(owner, availableBytes: 10, bytes: 8);

        next.RemainingBytes.Should().Be(10);
    }

    [Fact]
    public void Set_WhenAnUploadWasAddedAfterTheMeasureStarted_KeepsTheValueWithTheUpload()
    {
        var cache = Cache();
        var owner = Guid.NewGuid();
        cache.Set(owner, 100, _clock.GetUtcNow());
        var measureStarted = _clock.GetUtcNow();
        _clock.Advance(TimeSpan.FromSeconds(1));
        cache.Add(owner, 50);

        cache.Set(owner, 100, measureStarted);

        cache.TryGet(owner).Should().Be(150);
    }

    private StorageUsageCache Cache() => new(_clock, Options.Create(new QuotaOptions()));
}
