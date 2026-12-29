using AwesomeAssertions;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>What is sent and received at once, without comparing both sides whole (ADR 0073).</summary>
public sealed class DirectRoundTests
{
    [Fact]
    public async Task Run_WhenAFileIsNew_SendsItWithoutAComparison()
    {
        using var fixture = await WatchedAsync("a");
        Write(fixture, "new/b", "one");

        var result = await RunDirectAsync(fixture);

        fixture.Server.Entries["new/b"].Content.Should().Be("one");
        (result.IsCompared, result.NeedsComparison).Should().Be((false, false));
    }

    [Fact]
    public async Task Run_WhenAFileChanged_SendsItWithoutAComparison()
    {
        using var fixture = await WatchedAsync("a", "b");
        Write(fixture, "a", "a longer content");

        var result = await RunDirectAsync(fixture);

        fixture.Server.Entries["a"].Content.Should().Be("a longer content");
        result.IsCompared.Should().BeFalse();
    }

    [Fact]
    public async Task Run_WhenTheServerHasSomethingNew_ReceivesItWithoutAComparison()
    {
        using var fixture = await WatchedAsync("a");
        fixture.Server.Put("a", "changed there");
        fixture.Server.Put("new/b", "added there");

        var result = await RunDirectAsync(fixture);

        fixture.Read().Should().Equal(new Dictionary<string, string>(StringComparer.Ordinal) { ["a"] = "changed there", ["new/b"] = "added there" });
        (result.IsCompared, result.NeedsComparison).Should().Be((false, false));
    }

    // Sent as new, the file would lose its versions, its shares and its links on the server.
    [Fact]
    public async Task Run_WhenAFileMovedHere_LeavesItToTheComparison()
    {
        using var fixture = await WatchedAsync("f/a", "g/b");
        File.Move(fixture.PathOf("f/a"), fixture.PathOf("g/a"));
        Tell(fixture, "f/a", "g/a");
        Write(fixture, "g/b", "changed at the same time");

        var direct = await RunDirectAsync(fixture);
        var before = fixture.Server.Entries.Keys.ToList();
        await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        before.Should().Contain("f/a").And.NotContain("g/a");
        fixture.Server.Entries["g/b"].Content.Should().Be("changed at the same time");
        fixture.Server.Moved.Should().Equal("g/a");
    }

    [Fact]
    public async Task Run_WhenAFileIsNewWhileAnotherIsGone_WaitsUntilTheComparison()
    {
        using var fixture = await WatchedAsync("f/a", "g/b");
        File.Move(fixture.PathOf("f/a"), fixture.PathOf("moved"));
        Tell(fixture, "f/a");
        await RunDirectAsync(fixture);
        Tell(fixture, "moved");

        var direct = await RunDirectAsync(fixture);
        var before = fixture.Server.Entries.Keys.ToList();
        await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        before.Should().NotContain("moved");
        fixture.Server.Moved.Should().Equal("moved");
    }

    [Fact]
    public async Task Run_WhenAFileMovedOnTheServer_LeavesItToTheComparison()
    {
        using var fixture = await WatchedAsync("f/a", "g/b");
        fixture.Server.Rename("f/a", "g/a");

        var direct = await RunDirectAsync(fixture);
        var before = fixture.Read().Keys.ToList();
        await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        before.Should().BeEquivalentTo("f/a", "g/b");
        fixture.Read().Keys.Should().BeEquivalentTo("g/a", "g/b");
        fixture.Read(trash: true).Should().BeEmpty();
    }

    [Fact]
    public async Task Run_WhenAFileIsDeletedHere_LeavesItToTheComparison()
    {
        using var fixture = await WatchedAsync("a", "b");
        File.Delete(fixture.PathOf("a"));
        Tell(fixture, "a");

        var direct = await RunDirectAsync(fixture);
        var before = fixture.Server.Entries.Keys.ToList();
        var whole = await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        before.Should().Equal("a", "b");
        whole.IsCompared.Should().BeTrue();
        fixture.Server.Entries.Keys.Should().Equal("b");
    }

    [Fact]
    public async Task Run_WhenBothSidesChangedAFile_KeepsBothAtTheComparison()
    {
        using var fixture = await WatchedAsync("a", "b");
        Write(fixture, "a", "changed here");
        fixture.Server.Put("a", "changed there!");

        var direct = await RunDirectAsync(fixture);
        var before = fixture.Read()["a"];
        await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        before.Should().Be("changed here");
        fixture.Read().Values.Should().BeEquivalentTo("changed here", "changed there!", "content");
    }

    // Programs save under another name first, and rename at the end. That name was never sent: nothing moved.
    [Fact]
    public async Task Run_WhenATemporaryFileTookItsName_SendsItAtOnce()
    {
        using var fixture = await WatchedAsync("a");
        Write(fixture, "a.new", "a longer content");
        File.Move(fixture.PathOf("a.new"), fixture.PathOf("a"), overwrite: true);
        Tell(fixture, "a", "a.new");

        var result = await RunDirectAsync(fixture);

        fixture.Server.Entries["a"].Content.Should().Be("a longer content");
        result.IsCompared.Should().BeFalse();
    }

    [Fact]
    public async Task Run_WhenAnExcludedFolderReceivesAFile_SendsNothing()
    {
        using var fixture = await WatchedAsync("a", "left/b");
        fixture.Folder.Excluded = ["left"];
        await fixture.RunAsync();
        fixture.Round.Changes.NoteAll();
        await fixture.RunAsync();
        Write(fixture, "left/c", "one");
        fixture.Server.Put("left/d", "two");

        var result = await RunDirectAsync(fixture);

        fixture.Server.Entries.Keys.Should().NotContain("left/c");
        fixture.Read().Keys.Should().NotContain("left/d");
        result.NeedsComparison.Should().BeFalse();
    }

    [Fact]
    public async Task Run_WhenTheServerAddsANameThatDiffersByCase_DownloadsNothingOver()
    {
        using var fixture = await WatchedAsync(new Local.LocalNames(IsWindows: true, []), "Report");
        fixture.Server.Put("report", "another file");

        var direct = await RunDirectAsync(fixture);
        var whole = await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        whole.Problems.Should().ContainSingle().Which.Path.Should().Be("report");
        fixture.Read().Should().ContainSingle().Which.Value.Should().Be("content");
    }

    // A journal written all day must not be sent every few seconds, nor hold the other files back.
    [Fact]
    public async Task Run_WhenAFileKeepsChanging_SendsItLessAndLessOften()
    {
        using var fixture = await WatchedAsync(names: null, new SyncSettings { SettleTime = TimeSpan.Zero, MaximumRest = TimeSpan.FromHours(1), RestFactor = 100_000 });
        fixture.Server.Put("log", "nothing yet");
        fixture.Server.Put("b", "content");
        await fixture.RunAsync();
        Write(fixture, "log", "first line");
        await RunDirectAsync(fixture);
        Write(fixture, "log", "first line, second line");
        Write(fixture, "b", "changed once");

        var result = await RunDirectAsync(fixture);

        fixture.Server.Entries["log"].Content.Should().Be("first line");
        fixture.Server.Entries["b"].Content.Should().Be("changed once");
        result.Later.Should().BePositive();
        result.NeedsComparison.Should().BeFalse();
    }

    [Fact]
    public async Task Run_WhenTheWholeFolderMustBeRead_WaitsForTheComparison()
    {
        using var fixture = await WatchedAsync("a");
        Write(fixture, "b", "one");
        fixture.Round.Changes.NoteAll();

        var direct = await RunDirectAsync(fixture);
        var before = fixture.Server.Entries.Keys.ToList();
        await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        before.Should().Equal("a");
        fixture.Server.Entries.Keys.Should().Equal("a", "b");
    }

    [Fact]
    public async Task Run_WhenAnotherFileIsLeftAlone_StillTellsOfIt()
    {
        using var fixture = await WatchedAsync(new Local.LocalNames(IsWindows: true, []), "a");
        fixture.Server.Put("CON", "a name Windows keeps");
        var before = await fixture.RunAsync();
        Write(fixture, "b", "one");

        var result = await RunDirectAsync(fixture);

        before.Problems.Should().ContainSingle();
        result.Problems.Should().Equal(before.Problems);
        fixture.Server.Entries.Keys.Should().Contain("b");
        result.IsCompared.Should().BeFalse();
    }

    [Fact]
    public async Task Run_WhenTheFilesCanOnlyBeReceived_SendsNothing()
    {
        using var fixture = await WatchedAsync("a");
        fixture.Server.Access = new Remote.ServerAccess { IsReadOnly = true };
        await fixture.RunAsync();
        Write(fixture, "a", "changed here");

        var direct = await RunDirectAsync(fixture);
        await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        fixture.Server.Entries["a"].Content.Should().Be("content");
    }

    // Sent again at each change of any other file, a large one that the server refuses would keep the connection busy.
    [Fact]
    public async Task Run_WhenTheServerRefusedAFile_TriesItAgainOnlyAtTheComparisonOrOnceItChanged()
    {
        using var fixture = await WatchedAsync("a", "b");
        var tries = 0;
        fixture.Server.Uploading = () =>
        {
            tries++;
            throw new SyncException("The server refused it.");
        };
        Write(fixture, "a", "too large");
        var refused = await RunDirectAsync(fixture);
        Tell(fixture, "b");
        var still = await RunDirectAsync(fixture);
        var triedAtOnce = tries;
        Write(fixture, "a", "too large, changed");
        await RunDirectAsync(fixture);
        var triedOnceChanged = tries;

        await fixture.RunAsync();

        (triedAtOnce, triedOnceChanged, tries).Should().Be((1, 2, 3));
        refused.Problems.Should().ContainSingle().Which.Path.Should().Be("a");
        still.Problems.Should().ContainSingle().Which.Path.Should().Be("a");
    }

    [Fact]
    public async Task Run_WhenARefusedFileIsBackAsItWas_TellsOfItNoMore()
    {
        using var fixture = await WatchedAsync("a");
        var stamp = File.GetLastWriteTimeUtc(fixture.PathOf("a"));
        fixture.Server.Uploading = () => throw new SyncException("The server refused it.");
        Write(fixture, "a", "too large");
        await RunDirectAsync(fixture);

        Write(fixture, "a", "content");
        File.SetLastWriteTimeUtc(fixture.PathOf("a"), stamp);
        Tell(fixture, "a");
        var result = await RunDirectAsync(fixture);

        result.Problems.Should().BeEmpty();
    }

    // The user's choice follows the folder only while what was agreed on tells where it was.
    [Fact]
    public async Task Run_WhenAFolderIsRenamedOnBothSides_StillLeavesOutWhatTheUserExcluded()
    {
        using var fixture = await WatchedAsync("old/a", "old/b");
        fixture.Folder.Excluded = ["old/secret"];
        Write(fixture, "old/secret/s", "private");
        await fixture.RunAsync();
        fixture.Server.Rename("old", "new");
        Directory.Move(fixture.PathOf("old"), fixture.PathOf("new"));
        Tell(fixture, "old", "new");

        var direct = await RunDirectAsync(fixture);
        await fixture.RunAsync();
        await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        fixture.Server.Entries.Keys.Should().BeEquivalentTo("new", "new/a", "new/b");
    }

    [Fact]
    public async Task Run_WhenBothSidesLostAnEntry_LeavesWhatWasAgreedToTheComparison()
    {
        using var fixture = await WatchedAsync("a", "b");
        File.Delete(fixture.PathOf("a"));
        fixture.Server.Entries.Remove("a");
        Tell(fixture, "a");

        var direct = await RunDirectAsync(fixture);
        var agreed = fixture.Database.ReadAgreed().ContainsKey("a");
        await fixture.RunAsync();

        (direct.NeedsComparison, agreed, fixture.Database.ReadAgreed().ContainsKey("a")).Should().Be((true, true, false));
    }

    [Fact]
    public async Task Run_WhenARefusedFileWasCorrectedButStillSettles_SendsItSoonAfter()
    {
        using var fixture = await WatchedAsync(names: null, new SyncSettings { SettleTime = TimeSpan.FromSeconds(1), RestFactor = 0 });
        fixture.Server.Uploading = () => throw new SyncException("The server refused it.");
        WriteEarlier(fixture, "a", "too large");
        await RunDirectAsync(fixture);
        fixture.Server.Uploading = null;
        Write(fixture, "a", "short");
        WriteEarlier(fixture, "b", "another");
        var first = await RunDirectAsync(fixture);

        await Task.Delay(TimeSpan.FromSeconds(1.2), TestContext.Current.CancellationToken);
        await RunDirectAsync(fixture);

        first.Later.Should().NotBeNull();
        fixture.Server.Entries.Should().ContainKeys("a", "b");
    }

    // The system tells of the two halves of a move one after the other.
    [Fact]
    public async Task Run_WhenOnlyTheNewPlaceOfAMovedFileIsKnown_LeavesItToTheComparison()
    {
        using var fixture = await WatchedAsync("f/a", "g/b");
        File.Move(fixture.PathOf("f/a"), fixture.PathOf("g/a"));
        Tell(fixture, "g/a");

        var direct = await RunDirectAsync(fixture);
        await fixture.RunAsync();

        direct.NeedsComparison.Should().BeTrue();
        fixture.Server.Moved.Should().Equal("g/a");
        fixture.Server.Entries.Keys.Should().BeEquivalentTo("f", "g", "g/a", "g/b");
    }

    [Fact]
    public async Task Run_WhenAFileChangedDuringItsUpload_StillSendsTheOthers()
    {
        using var fixture = await WatchedAsync("a");
        fixture.Server.Uploading = () => Task.FromResult<string?>(null);
        Write(fixture, "a", "changes all the time");
        var interrupted = await RunDirectAsync(fixture);
        fixture.Server.Uploading = null;
        Write(fixture, "b", "new");

        var next = await RunDirectAsync(fixture);

        interrupted.Later.Should().NotBeNull();
        next.IsCompared.Should().BeFalse();
        (fixture.Server.Entries["a"].Content, fixture.Server.Entries["b"].Content).Should().Be(("changes all the time", "new"));
    }

    [Fact]
    public async Task Run_WhenTwoNewFoldersDifferOnlyByCase_DoesNotMixThem()
    {
        using var fixture = await WatchedAsync(new Local.LocalNames(IsWindows: true, []), "a");
        fixture.Server.Put("Dir/a", "one");
        fixture.Server.Put("dir/x", "two");

        await RunDirectAsync(fixture);
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().BeEquivalentTo("a", "Dir", "Dir/a", "dir", "dir/x");
    }

    private static void WriteEarlier(EngineFixture fixture, string path, string content)
    {
        Write(fixture, path, content);
        File.SetLastWriteTimeUtc(fixture.PathOf(path), DateTime.UtcNow.AddMinutes(-1));
    }

    private static Task<SyncResult> RunDirectAsync(EngineFixture fixture) => fixture.Round.RunAsync(answer: null, RoundScope.Direct, TestContext.Current.CancellationToken);

    private static void Tell(EngineFixture fixture, params string[] paths)
    {
        foreach (var path in paths)
        {
            fixture.Round.Changes.Note(path);
        }
    }

    private static void Write(EngineFixture fixture, string path, string content)
    {
        fixture.Write(path, content);
        Tell(fixture, path);
    }

    private static Task<EngineFixture> WatchedAsync(params string[] files) => WatchedAsync(names: null, files);

    private static Task<EngineFixture> WatchedAsync(Local.LocalNames? names, params string[] files) => WatchedAsync(names, settings: null, files);

    private static async Task<EngineFixture> WatchedAsync(Local.LocalNames? names, SyncSettings? settings, params string[] files)
    {
        var fixture = new EngineFixture(names, settings ?? new SyncSettings { SettleTime = TimeSpan.Zero, RestFactor = 0 });
        foreach (var file in files)
        {
            fixture.Write(file, "content");
        }

        fixture.Round.Changes.BeginWatch();
        await fixture.RunAsync();
        await fixture.RunAsync();
        fixture.Database.ReadAgreed().Values.Where(entry => entry.Kind == EntryKind.File).Should().HaveCount(files.Length);
        return fixture;
    }
}
