using System.Text;
using AwesomeAssertions;
using Tidhold.Packaging;

namespace Tidhold.Ctl.Tests;

/// <summary>The check that a release holds no path of the machine that built it (ADR 0017).</summary>
public sealed class ReleaseTraceScannerTests : IDisposable
{
    private const string BuildFolder = @"X:\Build\Someone\Tidhold";

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidhold-traces-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Find_WhenNoFileHoldsAPath_ReturnsNothing()
    {
        await WriteAsync("server/Tidhold.Server.dll", Encoding.UTF8.GetBytes("/_/src/Tidhold.Server/Program.cs"));

        var traces = await ReleaseTraceScanner.FindAsync(directory.FullName, [BuildFolder], Token);

        traces.Should().BeEmpty();
    }

    [Fact]
    public async Task Find_WhenABinaryHoldsThePathInUtf8_ReturnsTheFile()
    {
        await WriteAsync("server/Tidhold.Server.pdb", [0, 1, .. Encoding.UTF8.GetBytes(@"X:\Build\Someone\Tidhold\src\Program.cs"), 0]);

        var traces = await ReleaseTraceScanner.FindAsync(directory.FullName, [BuildFolder], Token);

        traces.Should().ContainSingle().Which.File.Should().Be("server/Tidhold.Server.pdb");
    }

    [Fact]
    public async Task Find_WhenABinaryHoldsThePathInUtf16WithOtherCaseAndSlashes_ReturnsTheFile()
    {
        await WriteAsync("ctl/tidholdctl.dll", Encoding.Unicode.GetBytes("x:/build/someone/tidhold/src/Program.cs"));

        var traces = await ReleaseTraceScanner.FindAsync(directory.FullName, [BuildFolder], Token);

        traces.Should().ContainSingle().Which.File.Should().Be("ctl/tidholdctl.dll");
    }

    [Fact]
    public async Task Find_WhenADocumentHoldsAGivenWord_ReturnsTheFileAndThatWord()
    {
        await WriteAsync("docs/progress.md", Encoding.UTF8.GetBytes("The copy lives under Someone's folder."));

        var traces = await ReleaseTraceScanner.FindAsync(directory.FullName, [BuildFolder, "someone"], Token);

        traces.Should().ContainSingle().Which.Should().Be(new ReleaseTrace("docs/progress.md", "someone"));
    }

    public void Dispose() => directory.Delete(recursive: true);

    private Task WriteAsync(string relativePath, byte[] content)
    {
        var path = Path.Combine(directory.FullName, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? directory.FullName);
        return File.WriteAllBytesAsync(path, content, Token);
    }
}
