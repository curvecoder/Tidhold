using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Tests;

/// <summary>What is offered to the trash of Tidhold after the user left something out.</summary>
public sealed class LeftOutEntriesTests
{
    private static readonly SyncProfile Link = new(new Uri("https://cloud.example.org/"), "ana", Path.GetTempPath(), "PC");

    private static readonly Dictionary<string, RemoteEntry> Remote = new(StringComparer.Ordinal)
    {
        ["a.txt"] = File("1"),
        ["b.tmp"] = File("2"),
        ["work"] = Folder(),
        ["work/build"] = Folder(),
        ["work/build/c.bin"] = File("3"),
        ["work/build/d.tmp"] = File("4"),
        ["work/build/keep"] = Folder(),
        ["work/build/keep/e.bin"] = File("5"),
        ["work/build-notes.txt"] = File("6"),
    };

    private static readonly ExclusionFilter Build = new(IsFolder: true, "build");
    private static readonly ExclusionFilter Temporary = new(IsFolder: false, "*.tmp");

    [Fact]
    public void Find_WhenAFolderIsFiltered_TakesItWholeAndCountsItsFiles()
    {
        var found = LeftOutEntries.Find(Remote, Link, Link with { Filters = [Build, Temporary] }, NotTaken, path => !string.Equals(path, "work/build/c.bin", StringComparison.Ordinal));

        found.Entries.Should().BeEquivalentTo([Of("b.tmp", isFolder: false, "b.tmp"), Of("work/build", isFolder: true, "work/build/c.bin", "work/build/d.tmp", "work/build/keep/e.bin")]);
        found.Should().BeEquivalentTo(new { Files = 4, OnlyInTidhold = 1 });
    }

    // Left out earlier, they may be in Tidhold only because the user wants them there.
    [Fact]
    public void Find_WhenAPartWasAlreadyLeftOut_LeavesThatPartInTidhold()
    {
        var before = Link with { ExcludedFolders = ["work/build/keep"], Filters = [Temporary] };

        var found = LeftOutEntries.Find(Remote, before, before with { Filters = [Temporary, Build] }, NotTaken, _ => true);

        found.Entries.Should().BeEquivalentTo([Of("work/build/c.bin", isFolder: false, "work/build/c.bin")]);
    }

    [Fact]
    public void Find_WhenAnotherLinkIsInsideTheFolder_LeavesItsFilesInTidhold()
    {
        var found = LeftOutEntries.Find(Remote, Link, Link with { ExcludedFolders = ["work"] }, (path, _) => SyncFolder.IsLeftOut(["work/build/keep"], path), _ => true);

        found.Entries.Select(entry => entry.Path).Should().BeEquivalentTo("work/build/c.bin", "work/build/d.tmp", "work/build-notes.txt");
    }

    [Fact]
    public void Find_WhenAFilterIsRemoved_FindsNothing() =>
        LeftOutEntries.Find(Remote, Link with { Filters = [Build] }, Link, NotTaken, _ => true).Files.Should().Be(0);

    // Two folders of the computer with all the files of the same account, linked under two names.
    [Theory]
    [InlineData("a.txt", true)]
    [InlineData("b.tmp", false)]
    [InlineData("Docs/c.txt", true)]
    [InlineData("Docs/d.tmp", true)]
    public void Rule_WhenAnotherLinkHasTheSameFiles_TellsWhatItSynchronises(string path, bool expected)
    {
        var other = Link with { Folder = Path.Combine(Link.Folder, "backup"), Filters = [Temporary] };
        var added = Link with { Folder = Path.Combine(Link.Folder, "docs"), RemoteFolder = "Docs", Main = "backup" };
        var link = Link with { Folder = Path.Combine(Link.Folder, "main") };

        TakenPaths.Rule("main", link, [("main", link), ("backup", other), ("docs", added)])(path, EntryKind.File).Should().Be(expected);
    }

    private static bool NotTaken(string path, EntryKind kind) => false;

    private static LeftOutEntry Of(string path, bool isFolder, params string[] files) => new(path, isFolder, files.ToDictionary(file => file, file => Remote[file].Tag, StringComparer.Ordinal));

    private static RemoteEntry File(string tag) => new(EntryKind.File, tag);

    private static RemoteEntry Folder() => new(EntryKind.Folder);
}
