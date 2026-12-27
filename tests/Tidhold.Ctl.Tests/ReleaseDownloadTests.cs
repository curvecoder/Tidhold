using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

/// <summary>
/// The update checks and extracts a private copy of the download, so a file replaced in the download folder after the
/// checks never reaches the installation.
/// </summary>
public sealed class ReleaseDownloadTests : IDisposable
{
    private readonly ControlFixture fixture = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Copy_WhenTheDownloadChangesAfterwards_KeepsTheFilesItCopied()
    {
        var archive = fixture.Archive("1.0.0");
        var original = await File.ReadAllBytesAsync(archive, Token);

        using var copy = await ReleaseDownload.CopyAsync(archive, fixture.Layout, maximumArchiveSize: 1 << 30, Token);
        await File.WriteAllTextAsync(archive, "replaced", Token);
        await File.WriteAllTextAsync(Path.Combine(fixture.Downloads, ReleaseChecksum.SumsFile), "replaced", Token);

        (await File.ReadAllBytesAsync(copy.Archive, Token)).Should().Equal(original);
        (await ReleaseSignature.FindProblemAsync(copy.Archive, fixture.Options.Value.SigningKeyFile, Token)).Should().BeNull();
        (await ReleaseChecksum.FindProblemAsync(copy.Archive, Token)).Should().BeNull();
    }

    [Fact]
    public async Task Copy_WhenMade_SitsInAFolderOnlyItsOwnerCanOpen()
    {
        var archive = fixture.Archive("1.0.0");

        using var copy = await ReleaseDownload.CopyAsync(archive, fixture.Layout, maximumArchiveSize: 1 << 30, Token);

        var folder = Path.GetDirectoryName(copy.Archive) ?? string.Empty;
        Path.GetDirectoryName(folder).Should().Be(fixture.Layout.ReleasesDirectory);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(folder).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public async Task Dispose_WhenTheCopyIsNoLongerNeeded_RemovesIt()
    {
        var archive = fixture.Archive("1.0.0");
        var copy = await ReleaseDownload.CopyAsync(archive, fixture.Layout, maximumArchiveSize: 1 << 30, Token);
        var folder = Path.GetDirectoryName(copy.Archive) ?? string.Empty;

        copy.Dispose();

        Directory.Exists(folder).Should().BeFalse();
    }

    [Fact]
    public async Task Copy_WhenTheArchiveIsLargerThanTheLimit_RefusesAndLeavesNoCopy()
    {
        // A link to /dev/zero in the download folder would otherwise fill the disk as root.
        var archive = fixture.Archive("1.0.0");

        var copy = () => ReleaseDownload.CopyAsync(archive, fixture.Layout, maximumArchiveSize: 16, Token);

        (await copy.Should().ThrowAsync<InvalidDataException>()).WithMessage("*Tidhold:Releases:MaximumArchiveSize*");
        Directory.EnumerateDirectories(fixture.Layout.ReleasesDirectory, ".download-*").Should().BeEmpty();
    }

    [Fact]
    public async Task Copy_WhenTheArchiveIsALink_RefusesIt()
    {
        var target = fixture.Archive("1.0.0");
        var link = Path.Combine(Path.GetDirectoryName(target) ?? string.Empty, "linked.tar.gz");
        try
        {
            File.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // Windows without developer mode cannot create links: there is nothing to refuse there, and Linux, where
            // tidholdctl runs, always can.
            return;
        }

        var copy = () => ReleaseDownload.CopyAsync(link, fixture.Layout, maximumArchiveSize: 1 << 30, Token);

        (await copy.Should().ThrowAsync<InvalidDataException>()).WithMessage("*not a regular file*");
    }

    [Fact]
    public async Task Copy_WhenTheChecksumsAreANamedPipe_RefusesThemWithoutWaiting()
    {
        if (!OperatingSystem.IsLinux())
        {
            // Only Linux runs tidholdctl as root, and only there can another account make a named pipe.
            return;
        }

        var archive = fixture.Archive("1.0.0");
        var sums = Path.Combine(Path.GetDirectoryName(archive) ?? string.Empty, ReleaseChecksum.SumsFile);
        File.Delete(sums);
        await NoFollowFileTests.MakePipeAsync(sums);

        var copy = Task.Run(() => ReleaseDownload.CopyAsync(archive, fixture.Layout, maximumArchiveSize: 1 << 30, Token), Token);
        var finished = await Task.WhenAny(copy, Task.Delay(TimeSpan.FromSeconds(10), Token));

        finished.Should().BeSameAs(copy, "opening a pipe with no writer must not wait");
        await FluentActions.Awaiting(() => copy).Should().ThrowAsync<InvalidDataException>();
    }

    public void Dispose() => fixture.Dispose();
}
