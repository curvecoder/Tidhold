using System.Text.Json;
using AwesomeAssertions;
using NetVips;
using Tidhold.Server.Previews;

namespace Tidhold.Server.Tests;

/// <summary>The thumbnail process, run here in the test process to check what it decodes and refuses (ADR 0018).</summary>
public sealed class ThumbnailWorkerTests : IDisposable
{
    private static readonly string[] AllLoaders = ["VipsForeignLoadPngSource", "VipsForeignLoadJpegSource"];

    private readonly string _work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "tidhold-worker-" + Guid.NewGuid().ToString("N"))).FullName;

    [Fact]
    public void Run_WhenTheSourceIsAnAllowedImage_WritesAWebpWithinTheSize()
    {
        Prepare(ThumbnailTests.Png(600, 300), maximumPixels: 1_000_000, AllLoaders);

        var outcome = ThumbnailWorker.Run(_work, TextWriter.Null);

        outcome.Should().Be(ThumbnailWorker.Made);
        using var thumbnail = Image.NewFromFile(Path.Combine(_work, ThumbnailWorker.OutputName));
        (thumbnail.Width, thumbnail.Height).Should().Be((64, 32));
    }

    [Fact]
    public void Run_WhenTheLoaderIsNotAllowed_ReturnsUnsupported()
    {
        Prepare(ThumbnailTests.Png(60, 30), maximumPixels: 1_000_000, ["VipsForeignLoadJpegSource"]);

        var outcome = ThumbnailWorker.Run(_work, TextWriter.Null);

        outcome.Should().Be(ThumbnailWorker.Unsupported);
        File.Exists(Path.Combine(_work, ThumbnailWorker.OutputName)).Should().BeFalse();
    }

    [Fact]
    public void Run_WhenTheImageHasMorePixelsThanAllowed_ReturnsUnsupported()
    {
        Prepare(ThumbnailTests.Png(60, 30), maximumPixels: 100, AllLoaders);

        var outcome = ThumbnailWorker.Run(_work, TextWriter.Null);

        outcome.Should().Be(ThumbnailWorker.Unsupported);
    }

    [Fact]
    public void Run_WhenTheSourceIsNotAnImage_ReturnsUnsupportedAndSaysWhy()
    {
        Prepare("not an image"u8.ToArray(), maximumPixels: 1_000_000, AllLoaders);
        using var error = new StringWriter();

        var outcome = ThumbnailWorker.Run(_work, error);

        outcome.Should().Be(ThumbnailWorker.Unsupported);
        error.ToString().Should().NotBeEmpty();
    }

    [Fact]
    public void Run_WhenTheRequestIsMissing_ReturnsFailed()
    {
        var outcome = ThumbnailWorker.Run(_work, TextWriter.Null);

        outcome.Should().Be(ThumbnailWorker.Failed);
    }

    public void Dispose() => Directory.Delete(_work, recursive: true);

    private void Prepare(byte[] source, long maximumPixels, string[] loaders)
    {
        File.WriteAllBytes(Path.Combine(_work, ThumbnailWorker.SourceName), source);
        var request = new ThumbnailRequest(Size: 64, Quality: 75, maximumPixels, loaders, LibvipsThreads: 1);
        File.WriteAllText(Path.Combine(_work, ThumbnailWorker.RequestName), JsonSerializer.Serialize(request));
    }
}
