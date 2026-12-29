using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>The files and folders kept out by a pattern (ADR 0069).</summary>
public sealed class ExclusionFilterTests
{
    private static readonly LocalNames Windows = new(IsWindows: true, []);

    // The quick answer of a comparison is the same as the one asked for each entry.
    [Fact]
    public void KeptOutLookup_ForAnyEntry_SaysTheSameAsTheFolder()
    {
        var place = Directory.CreateTempSubdirectory("tidhold-kept-out-");
        try
        {
            var folder = new SyncFolder(place.FullName, new LocalNames(IsWindows: true, []), TimeProvider.System)
            {
                Excluded = ["left", "a/left"],
                Filters = [new(true, "obj"), new(false, "*.log"), new(true, "a/b*"), new(false, "/top.txt"), new(false, "a/?/c.txt"), new(true, "x/y/z")],
            };
            string[] names = ["a", "b", "bb", "c.txt", "left", "LEFT", "obj", "d.log", "top.txt", "x", "y", "z", "top (conflict PC 2026-12-28 13-26-57).txt"];
            var paths = names.Concat(names.SelectMany(one => names.Select(two => $"{one}/{two}"))).Concat(names.SelectMany(one => names.SelectMany(two => names.Select(three => $"{one}/{two}/{three}")))).ToList();
            var lookup = new KeptOutLookup(folder);

            var different = paths.SelectMany(path => new[] { EntryKind.File, EntryKind.Folder, EntryKind.Unavailable }.Select(kind => (path, kind)))
                .Where(entry => lookup.Contains(entry.path, entry.kind) != folder.IsKeptOut(entry.path, entry.kind))
                .ToList();

            different.Should().BeEmpty();
            paths.Should().Contain(path => folder.IsKeptOut(path, EntryKind.File)).And.Contain(path => !folder.IsKeptOut(path, EntryKind.File));
        }
        finally
        {
            place.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(" *.tmp ", "*.tmp")]
    [InlineData("node_modules/", "node_modules")]
    [InlineData("/build", "/build")]
    [InlineData("src\\obj", "src/obj")]
    [InlineData("e\u0301t\u00e9", "\u00e9t\u00e9")]
    [InlineData("  ", null)]
    [InlineData("/", null)]
    [InlineData("../other", null)]
    [InlineData("a<b", null)]
    [InlineData("nul", null)]
    public void Read_WhenGivenText_KeepsOnlyWhatMayBeAName(string text, string? expected) =>
        (ExclusionFilter.Read(text, isFolder: false, Windows)?.Pattern).Should().Be(expected);

    [Theory]
    [InlineData("*.tmp", false, "a/b.TMP", EntryKind.File, true)]
    [InlineData("*.tmp", false, "a.tmp", EntryKind.Folder, false)]
    [InlineData("*.tmp", false, "a.tmp/b.txt", EntryKind.File, false)]
    [InlineData("build", true, "a/build", EntryKind.Folder, true)]
    [InlineData("build", true, "a/Build/b/c.txt", EntryKind.File, true)]
    [InlineData("build", true, "a/build", EntryKind.File, false)]
    [InlineData("build", true, "a/build", EntryKind.Unavailable, true)]
    [InlineData("build", true, "a/rebuild", EntryKind.Folder, false)]
    [InlineData("/build", true, "build/a.txt", EntryKind.File, true)]
    [InlineData("/build", true, "a/build", EntryKind.Folder, false)]
    [InlineData("a/*/obj", true, "a/b/obj", EntryKind.Folder, true)]
    [InlineData("a/*/obj", true, "a/b/c/obj", EntryKind.Folder, false)]
    [InlineData("?.txt", false, "a.txt", EntryKind.File, true)]
    [InlineData("?.txt", false, "ab.txt", EntryKind.File, false)]
    [InlineData("*", true, "", EntryKind.Folder, false)]
    [InlineData("a.ods", false, "x/a (conflict PC 2026-12-28 10-00-00).ods", EntryKind.File, true)]
    [InlineData("b.ods", false, "x/a (conflict PC 2026-12-28 10-00-00).ods", EntryKind.File, false)]
    public void Any_WhenGivenAnEntry_TellsFilesFromFolders(string pattern, bool isFolder, string path, object kind, bool expected) =>
        ExclusionFilter.Any([new ExclusionFilter(isFolder, pattern)], path, (EntryKind)kind).Should().Be(expected);

    [Theory]
    [InlineData("a.txt", "/a.txt", "b/a.txt")]
    [InlineData("a/star\u0086.txt", "a/star?.txt", "star\u0086.txt")]
    [InlineData("a/x*y\\z", "a/x?y?z", "a/xy")]
    public void At_WhenGivenAPath_LeavesOutThatEntryOnly(string path, string pattern, string other)
    {
        var filter = ExclusionFilter.At(path, isFolder: false);

        filter.Pattern.Should().Be(pattern);
        ExclusionFilter.Any([filter], path, EntryKind.Unavailable).Should().BeTrue();
        ExclusionFilter.Any([filter], other, EntryKind.File).Should().BeFalse();
    }

    [Fact]
    public async Task Round_WhenFoldersAreFiltered_LeavesThemOnBothSidesAndSendsAFileOfThatName()
    {
        using var fixture = new EngineFixture();
        fixture.Folder.Filters = [new ExclusionFilter(IsFolder: true, "build")];
        fixture.Write("build/out.bin", "one");
        fixture.Write("src/build/out.bin", "two");
        fixture.Write("docs/build", "a file");
        fixture.Server.Put("web/build/site.js", "there");
        fixture.Server.Put("web/index.html", "there");

        await fixture.RunAsync();
        var result = await fixture.RunAsync();

        result.Problems.Should().BeEmpty();
        fixture.Server.Entries.Keys.Should().Contain("docs/build").And.NotContain(path => path.EndsWith("out.bin", StringComparison.Ordinal));
        fixture.Read().Keys.Should().Contain("web/index.html").And.NotContain("web/build/site.js");
    }

    [Fact]
    public async Task Round_WhenFilesAreFiltered_LeavesThemAndSendsAFolderOfThatName()
    {
        using var fixture = new EngineFixture();
        fixture.Folder.Filters = [new ExclusionFilter(IsFolder: false, "*.tmp")];
        fixture.Write("a.tmp", "one");
        fixture.Write("cache.tmp/keep.txt", "two");
        fixture.Server.Put("b.tmp", "there");

        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Contain("cache.tmp/keep.txt").And.NotContain("a.tmp");
        fixture.Read().Keys.Should().NotContain("b.tmp");
    }

    [Fact]
    public async Task Round_WhenAFilteredFileIsDeletedOnOneSide_KeepsTheOther()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.log", "one");
        fixture.Write("b.log", "two");
        await fixture.RunAsync();
        await fixture.RunAsync();
        fixture.Folder.Filters = [new ExclusionFilter(IsFolder: false, "*.log")];

        File.Delete(fixture.PathOf("a.log"));
        fixture.Server.Entries.Remove("b.log");
        fixture.Server.Journal.Add("b.log");
        await fixture.RunAsync();

        fixture.Server.Entries.Should().ContainKey("a.log");
        fixture.Read().Should().ContainKey("b.log");
    }

    [Fact]
    public async Task Round_WhenAFolderHoldsAFilteredOne_KeepsThatPartOnceTheRestIsDeleted()
    {
        using var fixture = new EngineFixture();
        fixture.Folder.Filters = [new ExclusionFilter(IsFolder: true, "cache")];
        fixture.Write("work/a.txt", "one");
        fixture.Write("work/cache/b.bin", "two");
        await fixture.RunAsync();
        await fixture.RunAsync();

        foreach (var path in new[] { "work/a.txt", "work" })
        {
            fixture.Server.Entries.Remove(path);
            fixture.Server.Journal.Add(path);
        }

        await fixture.RunAsync(mayDeleteMany: true);

        fixture.Read().Keys.Should().Equal("work/cache/b.bin");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Round_WhenAFolderAboveAFilteredOneIsRenamed_StillLeavesItOut(bool isOnTheComputer)
    {
        using var fixture = new EngineFixture();
        fixture.Folder.Filters = [new ExclusionFilter(IsFolder: true, "docs/private"), new ExclusionFilter(IsFolder: false, "docs/*.key")];
        fixture.Write("docs/a.txt", "one");
        await fixture.RunAsync();
        await fixture.RunAsync();
        var kept = new List<ExclusionFilter>();
        fixture.Round.OnLeftOut = (more, _) =>
        {
            kept.AddRange(more.Filters);
            return Task.CompletedTask;
        };

        if (isOnTheComputer)
        {
            fixture.Write("docs/private/secret.txt", "stays here");
            fixture.Write("docs/b.key", "stays here");
            Directory.Move(fixture.PathOf("docs"), fixture.PathOf("papers"));
        }
        else
        {
            fixture.Server.Entries.Clear();
            fixture.Server.Put("papers/a.txt", "one");
            fixture.Server.Put("papers/private/secret.txt", "stays there");
            fixture.Server.Put("papers/b.key", "stays there");
        }

        await fixture.RunAsync();
        await fixture.RunAsync();

        kept.Should().BeEquivalentTo([new ExclusionFilter(IsFolder: true, "papers/private"), new ExclusionFilter(IsFolder: false, "papers/*.key")]);
        foreach (var path in new[] { "papers/private/secret.txt", "papers/b.key" })
        {
            fixture.Read().ContainsKey(path).Should().Be(isOnTheComputer);
            fixture.Server.Entries.ContainsKey(path).Should().Be(!isOnTheComputer);
        }
    }

    [Fact]
    public async Task Round_WhenTheOldNameIsUsedAgain_StillFollowsTheFolder()
    {
        using var fixture = new EngineFixture();
        fixture.Folder.Filters = [new ExclusionFilter(IsFolder: false, "docs/*.key")];
        fixture.Folder.Excluded = ["docs/private"];
        fixture.Write("docs/a.txt", "one");
        fixture.Write("docs/b.key", "stays here");
        fixture.Write("docs/private/c.txt", "stays here");
        await fixture.RunAsync();
        await fixture.RunAsync();

        Directory.Move(fixture.PathOf("docs"), fixture.PathOf("old"));
        fixture.Write("docs/new.txt", "another folder");
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Contain(["old/a.txt", "docs/new.txt"]).And.NotContain(["old/b.key", "old/private/c.txt"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Round_WhenNothingMatchesAtTheRename_StillLeavesOutWhatComesLater(bool isCut)
    {
        using var first = new EngineFixture();
        first.Write("work/a.txt", "one");
        await first.RunAsync();
        await first.RunAsync();
        using var second = first.Reopen(isCut, "work/cache");
        second.Folder.Filters = [new ExclusionFilter(IsFolder: true, "work/build")];

        Directory.Move(second.PathOf("work"), second.PathOf("projects"));
        await second.RunAsync();
        second.Write("projects/build/out.bin", "stays here");
        second.Write("projects/cache/out.bin", "stays here");
        await second.RunAsync();

        second.Server.Entries.Keys.Should().Contain("projects/a.txt").And.NotContain(["projects/build/out.bin", "projects/cache/out.bin"]);
    }

    [Fact]
    public void Find_WhenOneFileLeavesAFullFolder_SeesNoRename()
    {
        var agreed = new Dictionary<string, string>(StringComparer.Ordinal) { ["a/1.txt"] = "1", ["a/2.txt"] = "2", ["a/3.txt"] = "3", ["b/x/4.txt"] = "4" };
        var held = new Dictionary<string, string>(StringComparer.Ordinal) { ["a/1.txt"] = "1", ["a/2.txt"] = "2", ["c/3.txt"] = "3", ["d/x/4.txt"] = "4" };

        RenamedFolders.Find(held, agreed).Should().Equal(("b", "d"));
    }

    [Fact]
    public async Task Round_WhenAClearedPathIsInAFilteredFolder_FollowsARenameToo()
    {
        using var fixture = new EngineFixture();
        fixture.Folder.Excluded = ["docs/cache/private"];
        fixture.Folder.Filters = [new ExclusionFilter(IsFolder: true, "cache")];
        fixture.Write("docs/a.txt", "one");
        fixture.Write("docs/cache/private/secret.txt", "stays here");
        await fixture.RunAsync();
        await fixture.RunAsync();

        Directory.Move(fixture.PathOf("docs"), fixture.PathOf("papers"));
        await fixture.RunAsync();
        fixture.Folder.Filters = [];
        await fixture.RunAsync();

        fixture.Folder.Excluded.Should().Contain("papers/cache/private");
        fixture.Server.Entries.Keys.Should().NotContain("papers/cache/private/secret.txt");
    }

    // Sent as deletions and new files, the folder would lose its shares, its links and the versions of its files.
    [Fact]
    public void Plan_WhenARenamedFolderHoldsWhatIsLeftOut_MovesItWhole()
    {
        var local = new Dictionary<string, LocalEntry>(StringComparer.Ordinal)
        {
            ["new"] = new(EntryKind.Folder),
            ["new/a.txt"] = new(EntryKind.File, "1"),
            ["new/node_modules"] = new(EntryKind.Unavailable),
        };
        var remote = new Dictionary<string, RemoteEntry>(StringComparer.Ordinal) { ["old"] = new(EntryKind.Folder), ["old/a.txt"] = new(EntryKind.File, "t") };
        var agreed = new Dictionary<string, AgreedEntry>(StringComparer.Ordinal) { ["old"] = new(EntryKind.Folder), ["old/a.txt"] = new(EntryKind.File, "1", "t") };
        var snapshot = new SyncSnapshot(local, remote, agreed);

        var whole = SyncPlanner.Plan(snapshot with { LeftOut = new HashSet<string>(StringComparer.Ordinal) { "new/node_modules" } });

        whole.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Action = SyncAction.MoveRemote, From = "old", Path = "new" });
        SyncPlanner.Plan(snapshot).Should().HaveCountGreaterThan(1, "a name the server cannot hold is not known to be the same");
    }

    // A program that writes all day in what is left out had both sides compared without end.
    [Theory]
    [InlineData("left/out.bin", false)]
    [InlineData("cache/state.db", false)]
    [InlineData("a.tmp", false)]
    [InlineData("gone.tmp", false)]
    [InlineData("folder.tmp", true)]
    [InlineData("a.txt", true)]
    [InlineData(".tidhold-sync/mark", false)]
    public void IsWatched_WhenAChangeIsTold_LeavesAloneWhatIsKeptOut(string path, bool expected)
    {
        using var fixture = new EngineFixture();
        fixture.Folder.Excluded = ["left"];
        fixture.Folder.Filters = [new ExclusionFilter(IsFolder: true, "cache"), new ExclusionFilter(IsFolder: false, "*.tmp")];
        fixture.Write("a.tmp", "one");
        Directory.CreateDirectory(fixture.PathOf("folder.tmp"));

        fixture.Folder.IsWatched(path).Should().Be(expected);
    }
}
