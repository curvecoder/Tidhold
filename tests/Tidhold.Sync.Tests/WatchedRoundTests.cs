using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Tests;

/// <summary>Rounds that read again only the places the system told of (ADR 0071).</summary>
public sealed class WatchedRoundTests
{
    [Fact]
    public async Task Run_WhenAFileIsTold_SendsItAndNotWhatNobodyToldOf()
    {
        using var fixture = await WatchedAsync("told/a", "untold/a");
        fixture.Write("told/b", "one");
        fixture.Write("untold/b", "one");
        fixture.Round.Changes.Note("told/b");

        await fixture.RunAsync();
        var partial = fixture.Server.Entries.Keys.ToList();
        fixture.Round.Changes.NoteAll();
        await fixture.RunAsync();

        partial.Should().Contain("told/b").And.NotContain("untold/b");
        fixture.Server.Entries.Keys.Should().Contain("untold/b");
    }

    [Fact]
    public async Task Run_WhenAFileIsDeletedHere_DeletesItThere()
    {
        using var fixture = await WatchedAsync("a", "b");
        File.Delete(fixture.PathOf("a"));
        fixture.Round.Changes.Note("a");

        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Equal("b");
    }

    // The first round after the download sees the file it wrote itself: there is nothing to compare.
    [Fact]
    public async Task Run_AfterADownload_HasNothingLeftToDo()
    {
        using var fixture = await WatchedAsync("a");
        fixture.Server.Put("a", "from the server");

        var first = await fixture.RunAsync();
        var second = await fixture.RunAsync();
        fixture.Write("a", "changed again here");
        fixture.Round.Changes.Note("a");
        var third = await fixture.RunAsync();

        (first.Done, second.Done, third.Done).Should().Be((1, 0, 1));
        fixture.Server.Entries["a"].Content.Should().Be("changed again here");
    }

    [Fact]
    public async Task Run_WhenOnlyTheServerChanged_ReceivesTheChange()
    {
        using var fixture = await WatchedAsync("a");
        await fixture.RunAsync();
        fixture.Server.Put("new", "from the server");

        await fixture.RunAsync();

        (await File.ReadAllTextAsync(fixture.PathOf("new"), TestContext.Current.CancellationToken)).Should().Be("from the server");
    }

    [Fact]
    public async Task Run_WhenAFileDeletedByTheSynchronisationIsPutBack_SendsIt()
    {
        using var fixture = await WatchedAsync("a", "b");
        var date = File.GetLastWriteTimeUtc(fixture.PathOf("a"));
        await fixture.Server.DeleteAsync("a", fixture.Server.Entries["a"].Tag, TestContext.Current.CancellationToken);
        await fixture.RunAsync();
        fixture.Write("a", "content");
        File.SetLastWriteTimeUtc(fixture.PathOf("a"), date);
        fixture.Round.Changes.Note("a");

        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Contain("a");
    }

    [Fact]
    public async Task Run_WhenTheMissingFilesComeBack_AsksNoMore()
    {
        using var fixture = await WatchedAsync(new SyncSettings { SettleTime = TimeSpan.Zero, RestFactor = 0, MaximumDeletions = 1 }, "a", "b", "c");
        var away = Directory.CreateDirectory(fixture.Root + "-away").FullName;
        foreach (var name in new[] { "a", "b", "c" })
        {
            File.Move(fixture.PathOf(name), Path.Combine(away, name));
            fixture.Round.Changes.Note(name);
        }

        var asked = await fixture.RunAsync();
        foreach (var name in new[] { "a", "b", "c" })
        {
            File.Move(Path.Combine(away, name), fixture.PathOf(name));
            fixture.Round.Changes.Note(name);
        }

        var result = await fixture.RunAsync();

        (asked.NeedsAgreement, result.NeedsAgreement).Should().Be((3, 0));
    }

    [Fact]
    public async Task Run_WhenAFolderComesBack_ReceivesWhatChangedMeanwhile()
    {
        using var fixture = await WatchedAsync("p/a", "b");
        var away = fixture.Root + "-away";
        Directory.Move(fixture.PathOf("p"), away);
        fixture.Round.Changes.Note("p/a");
        fixture.Server.Put("p/a", "newer on the server");
        await fixture.RunAsync();
        Directory.Move(away, fixture.PathOf("p"));
        fixture.Round.Changes.Note("p");

        await fixture.RunAsync();
        await fixture.RunAsync();

        (await File.ReadAllTextAsync(fixture.PathOf("p/a"), TestContext.Current.CancellationToken)).Should().Be("newer on the server");
    }

    [Theory]
    [InlineData("build", true, false)]
    [InlineData("build/a.o", false, false)]
    [InlineData("away/a.txt", true, false)]
    [InlineData("a.txt", true, true)]
    public async Task IsNoted_WhenNothingStandsThereAnyMore_KeepsWhatMayBeKnown(string path, bool isNoted, bool isWatched)
    {
        using var fixture = await WatchedAsync();
        fixture.Folder.Filters = [ExclusionFilter.At("build", isFolder: true)];
        fixture.Folder.Excluded = ["away"];

        (fixture.Folder.IsNoted(path), fixture.Folder.IsWatched(path)).Should().Be((isNoted, isWatched));
    }

    // The failed file is tried again, although nothing tells of it.
    [Fact]
    public async Task Run_AfterAFailure_TriesAgain()
    {
        using var fixture = await WatchedAsync("a");
        fixture.Server.Put("a", "from the server");
        fixture.Server.Unreadable = "a";
        var failed = await fixture.RunAsync();
        fixture.Server.Unreadable = null;

        await fixture.RunAsync();

        failed.Problems.Should().ContainSingle();
        (await File.ReadAllTextAsync(fixture.PathOf("a"), TestContext.Current.CancellationToken)).Should().Be("from the server");
    }

    [Fact]
    public async Task Run_WhenNothingChangedSince_StillTellsOfTheConflict()
    {
        using var fixture = await WatchedAsync();
        fixture.Server.Put("a (conflict PC 2026-12-28 13-26-57).txt", "another version");
        await fixture.RunAsync();

        var result = await fixture.RunAsync();
        var again = await fixture.RunAsync();

        result.Conflicts.Should().ContainSingle();
        again.Conflicts.Should().Equal(result.Conflicts);
    }

    [Fact]
    public async Task Run_WhenDeletionsStillWait_AsksAgainWithoutDoingAnything()
    {
        using var fixture = await WatchedAsync(new SyncSettings { SettleTime = TimeSpan.Zero, RestFactor = 0, MaximumDeletions = 1 }, "a", "b", "c");
        foreach (var name in new[] { "a", "b", "c" })
        {
            File.Delete(fixture.PathOf(name));
            fixture.Round.Changes.Note(name);
        }

        var first = await fixture.RunAsync();
        var second = await fixture.RunAsync();
        await fixture.RunAsync(mayDeleteMany: true);

        (first.NeedsAgreement, second.NeedsAgreement).Should().Be((3, 3));
        second.Pending.Should().BeSameAs(first.Pending);
        fixture.Server.Entries.Should().BeEmpty();
    }

    private static Task<EngineFixture> WatchedAsync(params string[] files) => WatchedAsync(settings: null, files);

    // Both sides hold the files, and the folder has been read once.
    private static async Task<EngineFixture> WatchedAsync(SyncSettings? settings, params string[] files)
    {
        var fixture = new EngineFixture(settings: settings);
        foreach (var file in files)
        {
            fixture.Write(file, "content");
        }

        fixture.Round.Changes.BeginWatch();
        await fixture.RunAsync();

        // What the round before sent is read again once.
        await fixture.RunAsync();
        fixture.Database.ReadAgreed().Values.Where(entry => entry.Kind == EntryKind.File).Should().HaveCount(files.Length);
        return fixture;
    }
}
