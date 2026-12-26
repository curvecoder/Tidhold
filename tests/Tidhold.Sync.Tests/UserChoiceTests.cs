using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>What the user decides: how a conflict ends, and which folders are left out.</summary>
public sealed class UserChoiceTests
{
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
