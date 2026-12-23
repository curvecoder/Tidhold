using System.Diagnostics;
using AwesomeAssertions;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl.Tests;

/// <summary>
/// Root reads the manifests of a destination the service account can write: a link or a pipe put there between a check
/// and the opening must not make root read another file or wait forever (ADR 0050).
/// </summary>
public sealed class NoFollowFileTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("tidhold-nofollow-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _folder.Delete(recursive: true);

    [Fact]
    public void OpenRegular_WhenTheFileIsWithinTheLimit_OpensIt()
    {
        var path = Write("manifest.json", 10);

        using var stream = NoFollowFile.OpenRegular(path, maximumBytes: 10);

        stream.Should().NotBeNull();
    }

    [Fact]
    public void OpenRegular_WhenTheFileIsOverTheLimit_OpensNothing()
    {
        var path = Write("manifest.json", 11);

        using var stream = NoFollowFile.OpenRegular(path, maximumBytes: 10);

        stream.Should().BeNull();
    }

    [Fact]
    public void OpenRegular_WhenThePathIsALinkToAFileWithinTheLimit_OpensNothing()
    {
        var target = Write("elsewhere.json", 5);
        var path = Path.Combine(_folder.FullName, "manifest.json");
        if (!TryLink(path, target))
        {
            return;
        }

        using var stream = NoFollowFile.OpenRegular(path, maximumBytes: 10);

        stream.Should().BeNull();
    }

    [Fact]
    public async Task OpenRegular_WhenThePathIsAPipe_OpensNothingWithoutWaiting()
    {
        if (!OperatingSystem.IsLinux())
        {
            // Only Linux runs tidholdctl as root, and only there can the service account make a named pipe.
            return;
        }

        var path = Path.Combine(_folder.FullName, "manifest.json");
        await MakePipeAsync(path);

        var opening = Task.Run(() => NoFollowFile.OpenRegular(path, maximumBytes: 10), Token);
        var finished = await Task.WhenAny(opening, Task.Delay(TimeSpan.FromSeconds(10), Token));

        finished.Should().BeSameAs(opening, "opening a pipe with no writer must not wait");
        using var stream = await opening;
        stream.Should().BeNull();
    }

    internal static bool TryLink(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Windows refuses file links without administrator rights or developer mode. Linux, where root reads the
            // destination, always runs these tests.
            return false;
        }
    }

    internal static async Task MakePipeAsync(string path)
    {
        using var process = Process.Start(new ProcessStartInfo("mkfifo") { ArgumentList = { path }, UseShellExecute = false })
            ?? throw new InvalidOperationException("mkfifo did not start.");
        await process.WaitForExitAsync(Token);
        process.ExitCode.Should().Be(0);
    }

    private string Write(string name, int bytes)
    {
        var path = Path.Combine(_folder.FullName, name);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }
}
