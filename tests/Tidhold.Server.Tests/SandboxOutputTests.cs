using System.Diagnostics;
using AwesomeAssertions;
using Tidhold.Server.Previews;

namespace Tidhold.Server.Tests;

/// <summary>
/// What a sandboxed process left in its work folder is hostile (ADR 0018): a process taken over by a crafted file may leave
/// a link to the database instead of a thumbnail, a pipe that blocks the reader, or a file large enough to fill the disk.
/// </summary>
public sealed class SandboxOutputTests : IDisposable
{
    private const long Limit = 1_000;

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tidhold-output-" + Guid.NewGuid().ToString("N"));

    public SandboxOutputTests() => Directory.CreateDirectory(_folder);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CopyAsync_WhenTheOutputIsARegularFile_CopiesItIntoANewFile()
    {
        var output = Write("thumbnail.webp", 300);
        var copy = Path.Combine(_folder, "copy");

        var copied = await SandboxOutput.CopyAsync(output, copy, Limit, Token);

        copied.Should().BeTrue();
        (await File.ReadAllBytesAsync(copy, Token)).Should().Equal(await File.ReadAllBytesAsync(output, Token));
    }

    [Fact]
    public async Task CopyAsync_WhenTheOutputIsALinkToAnotherFile_RefusesIt()
    {
        var secret = Path.Combine(_folder, "outside", "tidhold.db");
        Directory.CreateDirectory(Path.GetDirectoryName(secret) ?? _folder);
        await File.WriteAllTextAsync(secret, "password hashes", Token);
        var output = Path.Combine(_folder, "thumbnail.webp");
        CreateLink(output, secret);
        var copy = Path.Combine(_folder, "copy");

        var copied = await SandboxOutput.CopyAsync(output, copy, Limit, Token);

        copied.Should().BeFalse();
        File.Exists(copy).Should().BeFalse();
    }

    [Fact]
    public async Task CopyAsync_WhenTheOutputIsEmpty_RefusesItWithoutOpeningIt()
    {
        // A named pipe reports a length of zero, and opening one blocks until someone writes to it.
        var output = Write("thumbnail.webp", 0);
        var copy = Path.Combine(_folder, "copy");

        var copied = await SandboxOutput.CopyAsync(output, copy, Limit, Token);

        copied.Should().BeFalse();
        File.Exists(copy).Should().BeFalse();
    }

    [Fact]
    public async Task CopyAsync_WhenTheOutputIsLargerThanTheLimit_RefusesItAndLeavesNoCopy()
    {
        var output = Write("thumbnail.webp", Limit + 1);
        var copy = Path.Combine(_folder, "copy");

        var copied = await SandboxOutput.CopyAsync(output, copy, Limit, Token);

        copied.Should().BeFalse();
        File.Exists(copy).Should().BeFalse();
    }

    [Fact]
    public async Task ReadTextAsync_WhenTheOutputIsText_WritesNothingInTheHostileFolder()
    {
        var output = Path.Combine(_folder, "error.txt");
        await File.WriteAllTextAsync(output, "The image is damaged.", Token);
        using var watcher = new FileSystemWatcher(_folder) { EnableRaisingEvents = true };
        var created = new List<string>();
        watcher.Created += (_, entry) => created.Add(entry.Name ?? string.Empty);

        var text = await SandboxOutput.ReadTextAsync(output, 9, Token);
        await Task.Delay(200, Token);

        text.Should().Be("The image");
        created.Should().BeEmpty();
    }

    [Fact]
    public async Task CopyAsync_WhenTheOutputIsMissing_ReturnsFalse()
    {
        var copied = await SandboxOutput.CopyAsync(Path.Combine(_folder, "none"), Path.Combine(_folder, "copy"), Limit, Token);

        copied.Should().BeFalse();
    }

    public void Dispose()
    {
        foreach (var link in Directory.EnumerateFileSystemEntries(_folder).Where(entry => new FileInfo(entry).LinkTarget is not null || new DirectoryInfo(entry).LinkTarget is not null))
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }
            else
            {
                File.Delete(link);
            }
        }

        Directory.Delete(_folder, recursive: true);
    }

    private string Write(string name, long length)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, new byte[length]);
        return path;
    }

    /// <summary>A symbolic link where the system allows one without administrator rights. A junction on Windows.</summary>
    private static void CreateLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(link, target);
            return;
        }

        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (var argument in new[] { "/c", "mklink", "/J", link, Path.GetDirectoryName(target) ?? target })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("cmd.exe did not start.");
        process.WaitForExit();
    }
}
