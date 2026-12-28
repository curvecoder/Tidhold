using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>Links and rights, which only a Linux disk lets a test make without being an administrator.</summary>
public sealed class LinuxFolderTests
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    [Fact]
    public async Task Round_WhenAPrivateFileIsReplacedOrInConflict_KeepsItPrivate()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no such rights.");
            return;
        }

        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        File.SetUnixFileMode(fixture.PathOf("a.txt"), OwnerOnly);
        await fixture.RunAsync();
        fixture.Server.Put("a.txt", "two from elsewhere");
        await fixture.RunAsync();
        var replaced = File.GetUnixFileMode(fixture.PathOf("a.txt"));
        fixture.Write("a.txt", "three from here");
        fixture.Server.Put("a.txt", "four from elsewhere");
        await fixture.RunAsync();

        replaced.Should().Be(OwnerOnly);
        Directory.EnumerateFiles(fixture.Root).Select(File.GetUnixFileMode).Should().HaveCount(2).And.OnlyContain(mode => mode == OwnerOnly);
        File.GetUnixFileMode(Path.Combine(fixture.Root, SyncFolder.OwnFolderName)).Should().Be(OwnerOnly | UnixFileMode.UserExecute);
    }

    [Fact]
    public async Task Clean_WhenTheTrashIsALink_DeletesNothingWhereItLeads()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Making a link needs an administrator on Windows.");
            return;
        }

        using var fixture = new EngineFixture();
        var elsewhere = Directory.CreateTempSubdirectory("tidhold-elsewhere-").FullName;
        Directory.CreateDirectory(Path.Combine(elsewhere, "2020-01-01"));
        Directory.CreateSymbolicLink(Path.Combine(fixture.Root, SyncFolder.OwnFolderName, "trash"), elsewhere);

        fixture.Folder.Clean(30);
        fixture.Write("a.txt", "one");
        await fixture.RunAsync();
        fixture.Server.Entries.Clear();
        var round = () => fixture.RunAsync();

        await round.Should().ThrowAsync<FolderUnavailableException>();
        Directory.EnumerateFileSystemEntries(elsewhere).Should().ContainSingle().Which.Should().EndWith("2020-01-01");
        fixture.Read().Should().ContainKey("a.txt");
        Directory.Delete(elsewhere, recursive: true);
    }

    [Fact]
    public void ReadFolder_WhenALinkIsOnTheWay_KeepsTheRealPath()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Making a link needs an administrator on Windows.");
            return;
        }

        var place = Directory.CreateTempSubdirectory("tidhold-links-").FullName;
        Directory.CreateDirectory(Path.Combine(place, "disk", "files"));
        Directory.CreateSymbolicLink(Path.Combine(place, "second"), Path.Combine(place, "disk"));
        Directory.CreateSymbolicLink(Path.Combine(place, "first"), Path.Combine(place, "second"));

        var (folder, _) = Profiles.SyncProfile.ReadFolder(Path.Combine(place, "first", "files", "new"), new Profiles.SyncPlaces("/none/config", "/none/data"));
        Directory.Delete(place, recursive: true);

        folder.Should().Be(Path.Combine(place, "disk", "files", "new"));
    }

    [Fact]
    public async Task Round_WhenAPipeIsInTheFolder_LeavesItAloneWithoutWaiting()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Windows has no such files.");
            return;
        }

        using var fixture = new EngineFixture();
        fixture.Write("empty.txt", string.Empty);
        using (var make = System.Diagnostics.Process.Start("mkfifo", [fixture.PathOf("pipe")]))
        {
            await make.WaitForExitAsync(TestContext.Current.CancellationToken);
        }

        var result = await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Equal("empty.txt");
        result.Problems.Should().ContainSingle().Which.Path.Should().Be("pipe");
    }

    [Fact]
    public async Task Round_WhenALinkIsInTheFolder_NeitherFollowsNorSendsIt()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Making a link needs an administrator on Windows.");
            return;
        }

        using var fixture = new EngineFixture();
        File.CreateSymbolicLink(fixture.PathOf("passwords"), "/etc/passwd");

        var result = await fixture.RunAsync();

        fixture.Server.Entries.Should().BeEmpty();
        result.Problems.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Path = "passwords", Kind = SyncProblemKind.Link });
    }
}
