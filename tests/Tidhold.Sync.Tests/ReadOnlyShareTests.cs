using System.Net;
using AwesomeAssertions;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>A folder shared with the user to read only: it receives, never sends, and never erases what the user wrote (ADR 0067).</summary>
public sealed class ReadOnlyShareTests : IDisposable
{
    private readonly EngineFixture _fixture = new();

    public ReadOnlyShareTests()
    {
        _fixture.Server.Put("a.txt", "one");
        _fixture.Server.Put("Deep/b.txt", "two");
        _fixture.Server.Access = new ServerAccess(IsReadOnly: true);
    }

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task Run_WhenAFileIsChangedHere_KeepsItAndTellsItWasNotSent()
    {
        await _fixture.RunAsync();
        _fixture.Write("a.txt", "mine, longer");
        _fixture.Write("new.txt", "added");

        var result = await _fixture.RunAsync();

        result.IsReadOnly.Should().BeTrue();
        result.Problems.Should().OnlyContain(problem => problem.Kind == SyncProblemKind.ReadOnly);
        result.Problems.Select(problem => problem.Path).Should().Equal("a.txt", "new.txt");
        _fixture.Read()["a.txt"].Should().Be("mine, longer");
        _fixture.Server.Entries["a.txt"].Content.Should().Be("one");
        _fixture.Server.Entries.Should().NotContainKey("new.txt");
    }

    [Fact]
    public async Task Run_WhenBothSidesChanged_KeepsBothHere()
    {
        await _fixture.RunAsync();
        _fixture.Write("a.txt", "mine, longer");
        _fixture.Server.Put("a.txt", "theirs");

        await _fixture.RunAsync();
        var result = await _fixture.RunAsync();

        _fixture.Read()["a.txt"].Should().Be("theirs");
        _fixture.Read().Values.Should().Contain("mine, longer");
        result.Conflicts.Should().ContainSingle();
        _fixture.Server.Entries.Keys.Should().Equal("Deep", "Deep/b.txt", "a.txt");
    }

    [Fact]
    public async Task Run_WhenAFileIsDeletedOrRenamedHere_BringsItBack()
    {
        await _fixture.RunAsync();
        File.Delete(_fixture.PathOf("a.txt"));
        Directory.Move(_fixture.PathOf("Deep"), _fixture.PathOf("Renamed"));

        await _fixture.RunAsync();

        _fixture.Read().Keys.Should().BeEquivalentTo("a.txt", "Deep/b.txt", "Renamed/b.txt");
        _fixture.Server.Entries.Keys.Should().Equal("Deep", "Deep/b.txt", "a.txt");
        _fixture.Server.Moved.Should().BeEmpty();
    }

    [Fact]
    public async Task Run_WhenTheOwnerDeletesAFile_PutsItInTheTrashHere()
    {
        for (var number = 0; number < 20; number++)
        {
            _fixture.Server.Put($"many/{number}.txt", "x");
        }

        await _fixture.RunAsync();
        _fixture.Server.Entries.Remove("a.txt");

        await _fixture.RunAsync();

        _fixture.Read().Should().NotContainKey("a.txt");
        _fixture.Read(trash: true).Values.Should().Contain("one");
    }

    [Fact]
    public async Task Run_WhenTheRightToWriteIsGiven_SendsWhatWaited()
    {
        await _fixture.RunAsync();
        _fixture.Write("a.txt", "mine, longer");
        await _fixture.RunAsync();
        _fixture.Server.Access = new ServerAccess();

        var result = await _fixture.RunAsync();

        result.Problems.Should().BeEmpty();
        _fixture.Server.Entries["a.txt"].Content.Should().Be("mine, longer");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Run_WhenAFileWasDeletedHereBeforeTheRightToWrite_BringsItBack(bool hasRoundBetween)
    {
        await _fixture.RunAsync();
        File.Delete(_fixture.PathOf("a.txt"));
        if (hasRoundBetween)
        {
            _fixture.Server.Unreadable = "a.txt";
            await _fixture.RunAsync();
            _fixture.Server.Unreadable = null;
        }

        _fixture.Server.Access = new ServerAccess();
        await _fixture.RunAsync();

        _fixture.Server.Entries.Should().ContainKey("a.txt", "nobody meant to delete the owner's file");
        _fixture.Read().Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task Run_WhenAFileIsDeletedHereAfterTheRightToWrite_DeletesItThere()
    {
        await _fixture.RunAsync();
        _fixture.Server.Access = new ServerAccess();
        await _fixture.RunAsync();
        File.Delete(_fixture.PathOf("a.txt"));

        await _fixture.RunAsync();

        _fixture.Server.Entries.Should().NotContainKey("a.txt");
    }

    [Fact]
    public async Task Run_WhenOnlyTheCaseIsChangedHere_StillReceivesTheChanges()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The disk must hold both names in one place.");
        await _fixture.RunAsync();
        File.Move(_fixture.PathOf("a.txt"), _fixture.PathOf("A.txt"));
        Directory.Move(_fixture.PathOf("Deep"), _fixture.PathOf("deep"));

        var quiet = await _fixture.RunAsync();
        _fixture.Server.Put("a.txt", "newer");
        _fixture.Server.Put("Deep/b.txt", "newer too");
        await _fixture.RunAsync();
        var result = await _fixture.RunAsync();

        quiet.RunAgain.Should().BeFalse();
        quiet.Problems.Should().BeEmpty();
        _fixture.Read().Values.Should().BeEquivalentTo("newer", "newer too");
        result.Problems.Should().BeEmpty();
    }

    [Fact]
    public async Task Run_WhenASharedFileIsInConflict_SendsNoOtherNameAndGoesOn()
    {
        using var fixture = new EngineFixture(files: ["a.txt"]);
        fixture.Server.Put("a.txt", "one");
        fixture.Server.Access = new ServerAccess(OnlyFile: "a.txt");
        await fixture.RunAsync();
        fixture.Write("a.txt", "mine, longer");
        fixture.Server.Put("a.txt", "theirs");
        await fixture.RunAsync();

        var result = await fixture.RunAsync();
        fixture.Write("a.txt", "settled by hand");
        await fixture.RunAsync();

        result.Conflicts.Should().ContainSingle();
        result.Problems.Should().BeEmpty();
        fixture.Server.Entries.Keys.Should().Equal("a.txt");
        fixture.Server.Entries["a.txt"].Content.Should().Be("settled by hand");
    }

    [Fact]
    public async Task Run_WhenTheSharedFileHasAnotherName_StopsRatherThanDeleteIt()
    {
        using var fixture = new EngineFixture(files: ["a.txt"]);
        fixture.Server.Put("a.txt", "one");
        fixture.Server.Access = new ServerAccess(OnlyFile: "a.txt");
        await fixture.RunAsync();
        fixture.Server.Entries.Remove("a.txt");
        fixture.Server.Put("b.txt", "one");
        fixture.Server.Access = new ServerAccess(OnlyFile: "b.txt");

        var run = () => fixture.RunAsync();

        (await run.Should().ThrowAsync<ServerUnavailableException>()).Which.Problem.Should().Be(ServerProblem.FolderGone);
        fixture.Read().Should().ContainKey("a.txt");
    }
}
