using AwesomeAssertions;
using Tidhold.Server.Previews;

namespace Tidhold.Server.Tests;

public sealed class WorkGateTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EnterAsync_WhenTheWaitingLimitIsReached_ReturnsNullAtOnce()
    {
        using var gate = new WorkGate(maximumConcurrent: 1, maximumWaiting: 1);
        using var running = await gate.EnterAsync(Token);
        var waiting = gate.EnterAsync(Token);

        using var refused = await gate.EnterAsync(Token);

        refused.Should().BeNull();
        running?.Dispose();
        using var admitted = await waiting;
        admitted.Should().NotBeNull();
    }

    [Fact]
    public void Trim_WhenTheCacheIsAboveItsSize_DeletesTheOldestFilesFirst()
    {
        var directory = Directory.CreateTempSubdirectory("tidhold-cache-");
        try
        {
            var start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            foreach (var (name, age) in new[] { ("old.webp", 0), ("middle.webp", 1), ("new.webp", 2) })
            {
                var path = Path.Combine(directory.FullName, name);
                File.WriteAllBytes(path, new byte[10]);
                File.SetLastWriteTimeUtc(path, start.AddDays(age));
            }

            PreviewCache.Trim(directory, maximumBytes: 20);

            directory.GetFiles().Select(file => file.Name).Should().BeEquivalentTo("middle.webp", "new.webp");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
