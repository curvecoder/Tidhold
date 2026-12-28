using AwesomeAssertions;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

public sealed class StagedFileWriterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WriteAsync_WhenTheBytesSinceTheLastFlushReachTheLimit_FlushesToDisk()
    {
        var flushes = await WriteAsync(writes: 6, bytesPerWrite: 400, flushToDiskBytes: 1000);

        flushes.Should().Be(2);
    }

    [Fact]
    public async Task WriteAsync_WhenTheBytesStayUnderTheLimit_LeavesThePagesToTheSystem()
    {
        var flushes = await WriteAsync(writes: 2, bytesPerWrite: 400, flushToDiskBytes: 1000);

        flushes.Should().Be(0);
    }

    [Fact]
    public async Task CompleteAsync_WhenBytesStillWait_PutsThemOnTheDisk()
    {
        var flushes = await WriteAsync(writes: 2, bytesPerWrite: 400, flushToDiskBytes: 1000, isCompleted: true);

        flushes.Should().Be(1, "an upload is only confirmed once a power cut can no longer take it back");
    }

    [Fact]
    public async Task CompleteAsync_WhenTheLastFlushTookEverything_DoesNotWaitAgain()
    {
        var flushes = await WriteAsync(writes: 3, bytesPerWrite: 400, flushToDiskBytes: 1200, isCompleted: true);

        flushes.Should().Be(1);
    }

    private static async Task<int> WriteAsync(int writes, int bytesPerWrite, long flushToDiskBytes, bool isCompleted = false)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.part");
        try
        {
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.Asynchronous);
            await using (stream.ConfigureAwait(false))
            {
                var writer = new StagedFileWriter(stream, flushToDiskBytes);
                for (var index = 0; index < writes; index++)
                {
                    await writer.WriteAsync(new byte[bytesPerWrite], Token);
                }

                if (isCompleted)
                {
                    await writer.CompleteAsync(Token);
                }

                new FileInfo(path).Length.Should().Be((long)writes * bytesPerWrite);
                return writer.FlushesToDisk;
            }
        }
        finally
        {
            File.Delete(path);
        }
    }
}
