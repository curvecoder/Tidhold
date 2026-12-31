using AwesomeAssertions;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>A folder that held files before it was linked, when the user says that Tidhold is right.</summary>
public sealed class FirstComparisonTests
{
    [Fact]
    public async Task Round_WhenTidholdIsRight_ReplacesTheFileThatDiffersAndKeepsItInTheTrash()
    {
        using var fixture = Create();
        fixture.Write("a/notes.txt", "older, from here");
        fixture.Server.Put("a/notes.txt", "newer");

        var result = await fixture.RunAsync();

        fixture.Read().Should().Equal(new Dictionary<string, string>(StringComparer.Ordinal) { ["a/notes.txt"] = "newer" });
        fixture.Read(trash: true).Values.Should().Equal("older, from here");
        result.Conflicts.Should().BeEmpty();
        fixture.Server.Entries["a/notes.txt"].Content.Should().Be("newer");
    }

    [Fact]
    public async Task Round_WhenFilesAreOnlyHere_AsksWithTheirNumberAndSizeBeforeAnything()
    {
        using var fixture = Create();
        fixture.Write("old/a.txt", "12345");
        fixture.Write("old/b.txt", "678");
        fixture.Server.Put("c.txt", "there");

        var result = await fixture.RunAsync();

        result.Pending.Should().BeEquivalentTo(new { Kind = PendingKind.OnlyHere, Count = 2, Bytes = 8L, Places = new[] { "old" }, CanLeaveOut = true });
        result.NeedsAgreement.Should().Be(2);
        fixture.Server.Entries.Keys.Should().Equal("c.txt");
        fixture.Read().Keys.Should().BeEquivalentTo("old/a.txt", "old/b.txt");
    }

    [Fact]
    public async Task Round_WhenTheUserWantsAnExactCopy_PutsWhatIsOnlyHereInTheTrash()
    {
        using var fixture = Create();
        fixture.Write("old/deep/a.txt", "mine");
        fixture.Write("same.txt", "same");
        fixture.Server.Put("same.txt", "same");

        await AnswerAsync(fixture, DeletionChoice.DeleteToo);

        fixture.Read().Keys.Should().Equal("same.txt");
        Directory.Exists(fixture.PathOf("old")).Should().BeFalse();
        fixture.Read(trash: true).Values.Should().Equal("mine");
        fixture.Server.Entries.Keys.Should().Equal("same.txt");
    }

    [Fact]
    public async Task Round_WhenTheUserWantsThemSent_SendsWhatIsOnlyHere()
    {
        using var fixture = Create();
        fixture.Write("old/a.txt", "mine");
        fixture.Write("notes.txt", "older");
        fixture.Server.Put("notes.txt", "newer");

        await AnswerAsync(fixture, DeletionChoice.PutBack);

        fixture.Server.Entries["old/a.txt"].Content.Should().Be("mine");
        fixture.Read()["notes.txt"].Should().Be("newer");
    }

    [Fact]
    public async Task Round_WhenTheUserKeepsThemUnsynchronised_LeavesThemOnBothSides()
    {
        using var fixture = Create();
        fixture.Write("old/a.txt", "mine");

        await AnswerAsync(fixture, DeletionChoice.LeaveOut);

        fixture.Read().Keys.Should().Equal("old/a.txt");
        fixture.Server.Entries.Should().BeEmpty();
        fixture.Folder.Excluded.Should().Equal("old");
    }

    [Fact]
    public async Task Round_WhenAnotherFileCameSinceTheQuestion_AsksAgain()
    {
        using var fixture = Create();
        fixture.Write("a.txt", "one");
        var asked = await fixture.RunAsync();
        fixture.Write("b.txt", "written since");

        var result = await fixture.Round.RunAsync(new DeletionAnswer(DeletionChoice.DeleteToo, asked.NeedsAgreement, asked.Pending), TestContext.Current.CancellationToken);

        (result.Pending?.Count).Should().Be(2);
        fixture.Read().Should().HaveCount(2);
    }

    // What the folder holds is hidden by the name both sides use, until the folder has another one.
    [Fact]
    public async Task Round_WhenAFolderHasTheNameOfAFile_AsksAboutWhatItHoldsBeforeItIsSent()
    {
        using var fixture = Create();
        fixture.Write("Notes/a.txt", "mine");
        fixture.Server.Put("Notes", "theirs");

        await fixture.RunAsync();
        var result = await fixture.RunAsync();

        (result.Pending?.Kind).Should().Be(PendingKind.OnlyHere);
        fixture.Server.Entries.Keys.Should().Equal("Notes");
        fixture.Read().Values.Should().Equal("mine");
    }

    // Held by a program for days, it must not decide of the conflicts to come, nor stop every new file with a question.
    [Fact]
    public async Task Round_WhenAFolderCannotBeSetAside_KeepsBothVersionsOfALaterConflict()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to rename a folder whose file is open.");
        using var fixture = Create();
        fixture.Write("Notes/a.txt", "mine");
        fixture.Server.Put("Notes", "theirs");
        await using var open = File.OpenRead(fixture.PathOf("Notes/a.txt"));
        await fixture.RunAsync();
        fixture.Write("new.txt", "mine too");
        fixture.Server.Put("new.txt", "theirs too");

        var result = await fixture.RunAsync();

        result.Pending.Should().BeNull();
        fixture.Read().Values.Should().Contain(["mine too", "theirs too"]);
    }

    [Fact]
    public async Task Round_WhenTheFirstPlanRanToItsEnd_KeepsBothVersionsOfALaterConflict()
    {
        using var fixture = Create();
        fixture.Server.Put("a.txt", "one");
        await fixture.RunAsync();
        fixture.Write("new.txt", "mine");
        fixture.Server.Put("new.txt", "theirs");

        var result = await fixture.RunAsync();

        result.Problems.Should().BeEmpty();
        fixture.Read().Values.Should().BeEquivalentTo("one", "mine", "theirs");
    }

    [Fact]
    public async Task Round_WhenTheServerWentAwayMeanwhile_IsStillAboutTheFirstComparison()
    {
        using var fixture = Create();
        fixture.Write("a.txt", "older");
        fixture.Server.Put("a.txt", "newer");
        fixture.Server.Failure = ServerProblem.Unreachable;
        var failed = () => fixture.RunAsync();
        await failed.Should().ThrowAsync<ServerUnavailableException>();
        fixture.Server.Failure = null;

        await fixture.RunAsync();

        fixture.Read().Values.Should().Equal("newer");
    }

    [Fact]
    public async Task Round_WhenTheFilesCanOnlyBeReceived_LeavesWhatIsOnlyHereWithoutAsking()
    {
        using var fixture = Create();
        fixture.Server.Access = new ServerAccess { IsReadOnly = true };
        fixture.Write("mine.txt", "mine");
        fixture.Server.Put("a.txt", "there");

        var result = await fixture.RunAsync();

        result.Pending.Should().BeNull();
        fixture.Read().Should().HaveCount(2);
    }

    private static EngineFixture Create()
    {
        var fixture = new EngineFixture();
        fixture.Database.First = FirstComparison.ServerIsRight;
        return fixture;
    }

    // The question, the answer, and the rounds that follow by themselves.
    private static async Task AnswerAsync(EngineFixture fixture, DeletionChoice choice)
    {
        var asked = await fixture.RunAsync();
        var result = await fixture.Round.RunAsync(new DeletionAnswer(choice, asked.NeedsAgreement, asked.Pending), TestContext.Current.CancellationToken);
        for (var round = 0; result.RunAgain && round < SyncRunner.MaximumFollowingRounds; round++)
        {
            result = await fixture.RunAsync();
        }

        result.Pending.Should().BeNull();
    }
}
