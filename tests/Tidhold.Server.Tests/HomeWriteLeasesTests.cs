using AwesomeAssertions;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

/// <summary>Writes in progress that a move waits for (ADR 0013).</summary>
public sealed class HomeWriteLeasesTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Block_WhileAWriteRuns_WaitsUntilItEnds()
    {
        var leases = new HomeWriteLeases();
        var owner = Guid.NewGuid();
        var lease = leases.TryEnter(owner);

        var block = leases.BlockAsync(owner, Token);
        await Task.Delay(100, Token);
        var waited = !block.IsCompleted;
        lease?.Dispose();
        await block.WaitAsync(TimeSpan.FromSeconds(5), Token);

        waited.Should().BeTrue();
    }

    [Fact]
    public async Task TryEnter_WhenTheHomeIsBlocked_RefusesUntilUnblocked()
    {
        var leases = new HomeWriteLeases();
        var owner = Guid.NewGuid();
        await leases.BlockAsync(owner, Token);

        var refused = leases.TryEnter(owner);
        var other = leases.TryEnter(Guid.NewGuid());
        leases.Unblock(owner);
        var allowed = leases.TryEnter(owner);

        refused.Should().BeNull();
        other.Should().NotBeNull();
        allowed.Should().NotBeNull();
    }
}
