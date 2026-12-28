using System.Text;
using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>What happens when something changes in the middle of an operation. No content may be lost, whichever side won.</summary>
public sealed class SyncRoundTests
{
    [Fact]
    public async Task Download_WhenTheFileIsEditedMeanwhile_KeepsBothVersions()
    {
        using var fixture = await AgreedAsync("a.txt", "one");
        fixture.Server.Put("a.txt", "from the server");
        fixture.Server.Meanwhile = () => fixture.Write("a.txt", "typed meanwhile");

        var first = await fixture.RunAsync();
        var afterFirst = fixture.Read()["a.txt"];
        await fixture.RunAsync();
        await fixture.RunAsync();

        first.RunAgain.Should().BeTrue();
        afterFirst.Should().Be("typed meanwhile", "the file being edited is not replaced");
        fixture.Read().Values.Should().BeEquivalentTo("typed meanwhile", "from the server");
        fixture.Server.Entries.Values.Select(entry => entry.Content).Should().BeEquivalentTo("typed meanwhile", "from the server");
    }

    [Fact]
    public async Task Reconcile_WhenTheFileIsWrittenDuringTheComparison_AgreesOnNothingYet()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        fixture.Server.Put("a.txt", "two");
        fixture.Server.Meanwhile = () => fixture.Write("a.txt", "two");

        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Read().Should().ContainKey("a.txt").WhoseValue.Should().Be("two");
        fixture.Server.Journal.Should().BeEmpty("the file has the content of the server, which needs no upload");
    }

    [Fact]
    public async Task Reconcile_WhenTheNameLeavesNoRoomForTheMarkOfTheConflict_ShortensItAndKeepsBoth()
    {
        using var fixture = new EngineFixture();
        var name = new string('é', 120) + ".txt";
        fixture.Write(name, "here");
        fixture.Server.Put(name, "there");

        await fixture.RunAsync();
        var conflict = (await fixture.RunAsync()).Conflicts.Should().ContainSingle().Subject;

        fixture.Read().Values.Should().BeEquivalentTo("here", "there");
        Encoding.UTF8.GetByteCount(conflict).Should().BeLessThanOrEqualTo(255);
        fixture.Folder.EndConflict(conflict, keepCopy: true).Should().BeTrue();
        fixture.Read().Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>(name, "here"));
    }

    [Fact]
    public async Task Download_WhenAFileAppearsAtItsPlaceMeanwhile_KeepsBoth()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "from the server");
        fixture.Server.Meanwhile = () => fixture.Write("a.txt", "typed meanwhile");

        await fixture.RunAsync();
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Read().Values.Should().BeEquivalentTo("typed meanwhile", "from the server");
    }

    [Fact]
    public async Task Upload_WhenTheServerChangesMeanwhile_KeepsBothVersions()
    {
        using var fixture = await AgreedAsync("a.txt", "one");
        fixture.Write("a.txt", "from here!");
        fixture.Server.Meanwhile = () => fixture.Server.Put("a.txt", "from elsewhere");

        await fixture.RunAsync();
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Read().Values.Should().BeEquivalentTo("from here!", "from elsewhere");
        fixture.Server.Entries.Values.Select(entry => entry.Content).Should().BeEquivalentTo("from here!", "from elsewhere");
    }

    [Fact]
    public async Task Upload_WhenTheFileIsEditedMeanwhile_SendsItAgain()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        fixture.Server.Meanwhile = () => fixture.Write("a.txt", "one and more");

        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Server.Entries["a.txt"].Content.Should().Be("one and more");
    }

    [Fact]
    public async Task Upload_WhenAnEditDuringItIsUndoneWithItsDate_SendsTheFileAgain()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        var date = File.GetLastWriteTimeUtc(fixture.PathOf("a.txt"));
        fixture.Server.Meanwhile = () => fixture.Write("a.txt", "two");
        await fixture.RunAsync();
        fixture.Server.Meanwhile = null;

        await File.WriteAllTextAsync(fixture.PathOf("a.txt"), "one", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(fixture.PathOf("a.txt"), date);
        await fixture.RunAsync();

        fixture.Server.Journal.Count(path => path.Equals("a.txt", StringComparison.Ordinal))
            .Should().Be(2, "nobody knows what the server read during the edit, and the file looks the same as before it");
    }

    [Fact]
    public async Task DeleteLocal_WhenTheServerStillHasTheFile_DoesNothing()
    {
        using var fixture = await AgreedAsync("a.txt", "one");
        fixture.Server.Unlisted.Add("a.txt");

        await fixture.RunAsync();

        fixture.Read().Should().ContainKey("a.txt", "the listing did not show it, but the question by name does");
    }

    [Fact]
    public async Task DeleteLocal_WhenTheFileIsGoneFromTheServer_KeepsItInTheTrash()
    {
        using var fixture = await AgreedAsync("a.txt", "one");
        fixture.Server.Entries.Clear();

        await fixture.RunAsync();

        fixture.Read().Should().BeEmpty();
        fixture.Read(trash: true).Values.Should().Equal("one");
    }

    [Fact]
    public async Task Round_WhenTheFolderIsAnotherOne_DeletesNothing()
    {
        using var fixture = await AgreedAsync("a.txt", "one");
        Directory.Delete(fixture.Root, recursive: true);
        Directory.CreateDirectory(fixture.Root);
        var round = () => fixture.RunAsync(mayDeleteMany: true);

        await round.Should().ThrowAsync<FolderUnavailableException>();
        fixture.Server.Entries.Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task DeleteRemote_WhenTheFileChangesMeanwhile_KeepsTheNewVersion()
    {
        using var fixture = await AgreedAsync("a.txt", "one");
        File.Delete(fixture.PathOf("a.txt"));
        fixture.Server.Meanwhile = () => fixture.Server.Put("a.txt", "changed elsewhere");

        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Read()["a.txt"].Should().Be("changed elsewhere");
    }

    [Fact]
    public async Task DeleteRemote_WhenAFolderReceivesAFileMeanwhile_KeepsTheFolder()
    {
        using var fixture = await AgreedAsync("f/a.txt", "one");
        Directory.Delete(fixture.PathOf("f"), recursive: true);

        // Arrives while the file is deleted, before the folder is.
        fixture.Server.Meanwhile = () => fixture.Server.Put("f/new.txt", "new");
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Read().Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["f/new.txt"] = "new" });
    }

    [Fact]
    public async Task Round_WhenTheListingIsCut_ChangesNothing()
    {
        using var fixture = await AgreedAsync("a.txt", "one");
        fixture.Server.Entries.Clear();
        fixture.Server.IsListingCut = true;
        var round = () => fixture.RunAsync();

        await round.Should().ThrowAsync<ServerUnavailableException>();
        fixture.Read().Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task Round_WhenTheServerWentBackToAnOlderBackup_KeepsBothVersions()
    {
        using var fixture = await AgreedAsync("a.txt", "newest");
        fixture.Server.Entries["a.txt"] = ("from the backup", "\"old\"");
        fixture.Server.HasForgotten = true;

        await fixture.RunAsync();
        fixture.Server.HasForgotten = false;
        await fixture.RunAsync();

        fixture.Read().Values.Should().BeEquivalentTo("newest", "from the backup");
    }

    [Fact]
    public async Task Round_WhenAFileAndAFolderHaveTheSameName_KeepsBoth()
    {
        using var fixture = new EngineFixture();
        fixture.Write("x", "a file here");
        fixture.Server.Put("x/a.txt", "in a folder there");

        await fixture.RunAsync();
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Read().Values.Should().BeEquivalentTo("a file here", "in a folder there");
        fixture.Read().Should().ContainKey("x/a.txt");
    }

    [Fact]
    public async Task Round_WhenAFolderOfTheServerHasARefusedName_NamesTheFolderOnce()
    {
        using var fixture = new EngineFixture(new LocalNames(IsWindows: true, []));
        fixture.Server.Entries["Lib:v2/argon2.h"] = ("content", "\"1\"");
        fixture.Server.Entries["Lib:v2/sub/types.h"] = ("content", "\"2\"");

        var result = await fixture.RunAsync();

        result.Problems.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Path = "Lib:v2", Kind = SyncProblemKind.Name });
    }

    // A star whose name was read in the wrong alphabet: its characters are there, but nothing shows them.
    [Fact]
    public async Task Round_WhenANameHoldsInvisibleCharacters_SaysThatItIsTheName()
    {
        using var fixture = new EngineFixture();
        fixture.Write("Lucky \u00e2\u0098\u0086 Star.cht", "content");

        var result = await fixture.RunAsync();

        result.Problems.Should().ContainSingle().Which.Kind.Should().Be(SyncProblemKind.Name);
        fixture.Server.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("../outside.txt", "..")]
    [InlineData("a/../../outside.txt", "a/..")]
    [InlineData("C:/outside.txt", "C:")]
    [InlineData("a\\b.txt", "a\\b.txt")]
    [InlineData("nul", "nul")]
    [InlineData("what?.txt", "what?.txt")]
    [InlineData("dot.", "dot.")]
    [InlineData(".tidhold-sync/folder-id", ".tidhold-sync/folder-id")]
    public async Task Round_WhenTheServerNamesWhatWindowsCannotHold_LeavesItAlone(string path, string refused)
    {
        using var fixture = new EngineFixture(new LocalNames(IsWindows: true, []));
        fixture.Server.Entries[path] = ("content", "\"1\"");

        var result = await fixture.RunAsync();

        var kind = path.StartsWith(SyncFolder.OwnFolderName, StringComparison.Ordinal) ? SyncProblemKind.CannotBeHeld : SyncProblemKind.Name;
        result.Problems.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Path = refused, Kind = kind });
        fixture.Read().Should().BeEmpty();
        fixture.Server.Entries.Should().ContainKey(path);
    }

    [Fact]
    public async Task Round_WhenTwoNamesDifferByCase_TakesOneAndReportsTheOther()
    {
        using var fixture = new EngineFixture(new LocalNames(IsWindows: true, []));
        fixture.Server.Put("A.txt", "upper");
        fixture.Server.Put("a.txt", "lower");

        await fixture.RunAsync();
        var result = await fixture.RunAsync();

        fixture.Read().Should().ContainSingle();
        result.Problems.Should().ContainSingle();
        fixture.Server.Entries.Should().HaveCount(2, "the other one stays on the server");
    }

    [Fact]
    public async Task Round_WhenTwoFoldersDifferByCase_TakesOneAndLeavesTheOtherWhole()
    {
        using var fixture = new EngineFixture(new LocalNames(IsWindows: true, []));
        fixture.Server.Put("Photos/a.txt", "upper");
        fixture.Server.Put("photos/b.txt", "lower");
        fixture.Server.Put("photos/deep/c.txt", "lower");

        await fixture.RunAsync();
        await fixture.RunAsync();
        var result = await fixture.RunAsync();

        fixture.Read().Keys.Should().Equal("Photos/a.txt");
        fixture.Server.Entries.Keys.Should().BeEquivalentTo("Photos", "Photos/a.txt", "photos", "photos/b.txt", "photos/deep", "photos/deep/c.txt");
        fixture.Server.Moved.Should().BeEmpty();
        result.Problems.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Round_WhenOnlyIgnoredFilesRemainInADeletedFolder_DeletesTheFolder()
    {
        using var fixture = await AgreedAsync("f/a.txt", "one");
        fixture.Write("f/Thumbs.db", "made by the system");
        fixture.Server.Entries.Clear();

        await fixture.RunAsync();

        Directory.Exists(fixture.PathOf("f")).Should().BeFalse();
        fixture.Server.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task Upload_WhenTheFileWasJustWritten_WaitsUntilItIsSettled()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.FromMinutes(1) });
        fixture.Write("a.txt", "being written");

        var tooSoon = await fixture.RunAsync();
        File.SetLastWriteTimeUtc(fixture.PathOf("a.txt"), DateTime.UtcNow.AddMinutes(-2));
        await fixture.RunAsync();

        tooSoon.Done.Should().Be(0);
        fixture.Server.Entries.Should().ContainKey("a.txt");
    }

    [Fact]
    public void Clean_WhenTheTrashIsOld_DeletesOnlyWhatIsPastItsTime()
    {
        using var fixture = new EngineFixture();
        var trash = Path.Combine(fixture.Root, SyncFolder.OwnFolderName, "trash");
        var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        foreach (var name in new[] { "2020-01-01", today, "not a day" })
        {
            Directory.CreateDirectory(Path.Combine(trash, name));
        }

        fixture.Folder.Clean(30);

        Directory.EnumerateDirectories(trash).Select(Path.GetFileName).Should().BeEquivalentTo(today, "not a day");
    }

    private static async Task<EngineFixture> AgreedAsync(string path, string content)
    {
        var fixture = new EngineFixture();
        fixture.Write(path, content);
        await fixture.RunAsync();
        await fixture.RunAsync();
        return fixture;
    }
}
