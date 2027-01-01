using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>What the user decides: how a conflict ends, and which folders are left out.</summary>
public sealed class UserChoiceTests
{
    [Fact]
    public async Task Round_WhenTheFolderIsAWholeDisk_LeavesWhatTheSystemKeepsOnIt()
    {
        using var fixture = new EngineFixture();
        fixture.Mounts.Add(fixture.Root);
        fixture.Write("pagefile.sys", "memory");
        fixture.Write("$RECYCLE.BIN/S-1-5-21/old.txt", "deleted");
        fixture.Write("lost+found/x", "piece");
        fixture.Write(".Trash-1000/files/old.txt", "deleted");
        fixture.Write("notes.txt", "mine");
        fixture.Write("Deep/lost+found/y", "mine too");

        var result = await fixture.RunAsync();

        fixture.Server.Entries.Where(entry => entry.Value.Content is not null).Select(entry => entry.Key).Should().Equal("Deep/lost+found/y", "notes.txt");
        result.Problems.Should().BeEmpty();
    }

    // Names a system uses at the top of a disk are ordinary ones anywhere else.
    [Theory]
    [InlineData("Recovery")]
    [InlineData("lost+found")]
    [InlineData("Recycler")]
    public async Task Round_WhenAFolderOfTheUserHasANameOfTheSystem_SynchronisesIt(string name)
    {
        using var fixture = new EngineFixture();
        fixture.Write($"{name}/keys.txt", "mine");

        await fixture.RunAsync();

        fixture.Server.Entries.Should().ContainKey($"{name}/keys.txt");
    }

    [Theory]
    [InlineData("Budget (conflict PC 2026-12-26 14-32-05).ods", "Budget.ods")]
    [InlineData("a/Notes (conflict PC of Ana 2026-12-26 14-32-05 2)", "a/Notes")]
    [InlineData("Budget (conflict).ods", null)]
    [InlineData("a (conflict PC 2026-12-26 14-32-05).d/b.txt", null)]
    public void OriginalOf_WhenGivenAName_FindsTheOneBeforeTheConflict(string path, string? expected) => ConflictName.OriginalOf(path).Should().Be(expected);

    [Theory]
    [InlineData("a/Budget.ods", false)]
    [InlineData(".hidden", false)]
    [InlineData("Folder.old", true)]
    public void Of_WhenReadBack_GivesTheSamePath(string path, bool isFolder)
    {
        var time = new DateTimeOffset(2026, 12, 26, 14, 32, 5, TimeSpan.Zero);

        ConflictName.OriginalOf(ConflictName.Of(path, isFolder, "PC", time, 3)).Should().Be(path);
    }

    [Fact]
    public async Task EndConflict_WhenTheNameWasShortened_KeepsTheChosenVersionUnderTheFirstName()
    {
        using var fixture = new EngineFixture();
        var name = new string('a', 240) + ".txt";
        fixture.Write(name, "computer");
        fixture.Server.Put(name, "server");
        await fixture.RunAsync();
        var conflict = (await fixture.RunAsync()).Conflicts.Should().ContainSingle().Subject;

        fixture.Folder.EndConflict(conflict, keepCopy: true).Should().BeTrue();

        fixture.Read().Should().ContainSingle().Which.Should().Be(new KeyValuePair<string, string>(name, "computer"));
    }

    [Fact]
    public async Task EndConflict_WhenTwoLongNamesMayBeTheOriginal_ChangesNothing()
    {
        using var fixture = new EngineFixture();
        var (first, second) = (new string('a', 235) + " 1.txt", new string('a', 235) + " 2.txt");
        fixture.Write(first, "another file");
        fixture.Write(second, "computer");
        fixture.Server.Put(second, "server");
        await fixture.RunAsync();
        var conflict = (await fixture.RunAsync()).Conflicts.Should().ContainSingle().Subject;

        fixture.Folder.EndConflict(conflict, keepCopy: true).Should().BeFalse();

        fixture.Read().Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { [first] = "another file", [second] = "server", [conflict] = "computer" });
    }

    [Theory]
    [InlineData("txt")]
    [InlineData("a title written after an early point")]
    public void Of_WhenTheNameIsLong_FitsOnADisk(string end)
    {
        var name = "1." + new string('b', 200) + "." + end + new string('c', 60 - end.Length);

        var copy = ConflictName.Of(name, isFolder: false, "PC", new DateTimeOffset(2026, 12, 26, 14, 32, 5, TimeSpan.Zero), 1);

        System.Text.Encoding.UTF8.GetByteCount(copy).Should().BeLessThanOrEqualTo(255);
        ConflictName.IsCopyOf(copy, name, StringComparer.Ordinal).Should().BeTrue();
        ConflictName.IsCopyOf(copy, copy, StringComparer.Ordinal).Should().BeFalse();
    }

    [Theory]
    [InlineData(true, "computer", "server")]
    [InlineData(false, "server", "computer")]
    public async Task EndConflict_WhenTheUserChose_KeepsOneAndPutsTheOtherInTheTrash(bool keepCopy, string kept, string trashed)
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "computer");
        fixture.Server.Put("a.txt", "server");
        await fixture.RunAsync();
        var conflict = (await fixture.RunAsync()).Conflicts.Should().ContainSingle().Subject;

        fixture.Folder.EndConflict(conflict, keepCopy).Should().BeTrue();
        var after = await fixture.RunAsync(mayDeleteMany: true);

        fixture.Read().Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["a.txt"] = kept });
        fixture.Read(trash: true).Values.Should().Contain(trashed);
        fixture.Server.Entries.Keys.Should().Equal("a.txt");
        fixture.Server.Entries["a.txt"].Content.Should().Be(kept);
        after.Conflicts.Should().BeEmpty("the round found none any more");
    }

    // A second click, or a copy deleted by hand: nothing changed in the file that is kept.
    [Fact]
    public async Task EndConflict_WhenTheCopyIsAlreadyGone_IsEndedForTheOriginalOnly()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "computer");
        fixture.Server.Put("a.txt", "server");
        await fixture.RunAsync();
        var conflict = (await fixture.RunAsync()).Conflicts.Should().ContainSingle().Subject;
        fixture.Folder.EndConflict(conflict, keepCopy: false);

        fixture.Folder.EndConflict(conflict, keepCopy: false).Should().BeTrue();
        fixture.Folder.EndConflict(conflict, keepCopy: true).Should().BeFalse("the version to keep is no longer there");

        fixture.Read().Keys.Should().Equal("a.txt");
    }

    [Fact]
    public async Task EndConflict_WhenTheCopyIsOpenElsewhere_LeavesTheOriginalInItsPlace()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Linux moves an open file.");
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "computer");
        fixture.Server.Put("a.txt", "server");
        await fixture.RunAsync();
        var conflict = (await fixture.RunAsync()).Conflicts.Should().ContainSingle().Subject;
        await using (new FileStream(fixture.PathOf(conflict), FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            fixture.Folder.Invoking(folder => folder.EndConflict(conflict, keepCopy: true)).Should().Throw<IOException>();
        }

        fixture.Read().Should().ContainKey("a.txt", "a missing original would be deleted on the server").WhoseValue.Should().Be("server");
    }

    [Fact]
    public async Task EndConflict_WhenTheOriginalIsGone_KeepsTheLastVersion()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "computer");
        fixture.Server.Put("a.txt", "server");
        await fixture.RunAsync();
        var conflict = (await fixture.RunAsync()).Conflicts.Should().ContainSingle().Subject;
        File.Delete(fixture.PathOf("a.txt"));

        fixture.Folder.EndConflict(conflict, keepCopy: false).Should().BeFalse();

        fixture.Read().Keys.Should().Equal(conflict);
    }

    [Fact]
    public async Task Round_WhenAFolderIsLeftOut_TouchesItOnNeitherSide()
    {
        using var first = new EngineFixture();
        first.Server.Put("photos/a.txt", "one");
        first.Server.Put("papers/b.txt", "two");
        await first.RunAsync();

        using var second = first.Reopen(isCut: false, "photos");
        File.Delete(second.PathOf("photos/a.txt"));
        second.Write("photos/local.txt", "stays here");
        second.Server.Put("photos/c.txt", "stays there");
        second.Server.Put("papers/d.txt", "comes");
        var result = await second.RunAsync();

        result.Problems.Should().BeEmpty("the user asked for it");
        second.Server.Entries.Keys.Should().Equal("papers", "papers/b.txt", "papers/d.txt", "photos", "photos/a.txt", "photos/c.txt");
        second.Read().Keys.Should().BeEquivalentTo("papers/b.txt", "papers/d.txt", "photos/local.txt");
    }

    [Fact]
    public async Task Round_WhenAFolderIsTakenBack_JoinsBothSidesWithoutDeleting()
    {
        using var first = new EngineFixture();
        first.Server.Put("photos/a.txt", "one");
        await first.RunAsync();
        using var second = first.Reopen(isCut: false, "photos");
        File.Delete(second.PathOf("photos/a.txt"));
        await second.RunAsync();

        using var third = second.Reopen(isCut: false);
        await third.RunAsync();

        third.Read().Keys.Should().Equal("photos/a.txt");
        third.Server.Entries.Keys.Should().Contain("photos/a.txt");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Round_WhenAFolderAboveALeftOutOneIsRenamed_StillLeavesItOut(bool isOnTheComputer)
    {
        using var first = new EngineFixture();
        first.Server.Put("docs/a.txt", "one");
        await first.RunAsync();
        using var second = first.Reopen(isCut: false, "docs/private");
        if (isOnTheComputer)
        {
            second.Write("docs/private/secret.txt", "stays here");
            await second.RunAsync();
            Directory.Move(second.PathOf("docs"), second.PathOf("papers"));
        }
        else
        {
            second.Server.Put("docs/private/secret.txt", "stays there");
            await second.RunAsync();
            second.Server.Entries.Clear();
            second.Server.Put("papers/a.txt", "one");
            second.Server.Put("papers/private/secret.txt", "stays there");
        }

        var kept = new List<string>();
        second.Round.OnLeftOut = (more, _) =>
        {
            kept.AddRange(more.Paths);
            return Task.CompletedTask;
        };
        await second.RunAsync();
        await second.RunAsync();

        kept.Should().Equal("papers/private");
        second.Read().ContainsKey("papers/private/secret.txt").Should().Be(isOnTheComputer);
        second.Server.Entries.ContainsKey("papers/private/secret.txt").Should().Be(!isOnTheComputer);
    }

    [Fact]
    public async Task Round_WhenAFileFollowedAloneHasAConflict_SendsAndTellsBothVersions()
    {
        using var engine = new EngineFixture(files: ["base.kdbx"]);
        engine.Server.Put("base.kdbx", "from the phone");
        engine.Write("base.kdbx", "from the computer");

        await engine.RunAsync();
        var last = await engine.RunAsync();

        last.Conflicts.Should().ContainSingle();
        engine.Server.Entries.Values.Select(entry => entry.Content).Should().BeEquivalentTo("from the phone", "from the computer");
    }

    [Fact]
    public async Task Round_WhenTheOnlyFollowedFileIsGoneFromTheServer_AsksFirst()
    {
        using var engine = new EngineFixture(files: ["base.kdbx"]);
        engine.Server.Put("base.kdbx", "secrets");
        await engine.RunAsync();
        engine.Server.Entries.Clear();

        var result = await engine.RunAsync();

        result.NeedsAgreement.Should().Be(1);
        engine.Read().Should().ContainKey("base.kdbx");
    }

    [Fact]
    public void NoteChange_WhenThereAreTooMany_KeepsTheLastOnes()
    {
        using var fixture = new EngineFixture();
        foreach (var name in new[] { "a", "b", "c" })
        {
            fixture.Database.NoteChange(new SyncChange(SyncAction.Upload, name, string.Empty, DateTimeOffset.UnixEpoch), kept: 2);
        }

        fixture.Database.ReadChanges().Select(change => change.Path).Should().Equal("c", "b");
    }
}
