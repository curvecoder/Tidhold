using AwesomeAssertions;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;
using Xunit;

namespace Tidhold.Sync.Tests;

/// <summary>What the user may answer when many files are gone from one side (ADR 0063).</summary>
public sealed class PendingDeletionTests
{
    private const int Files = 12;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Round_WhenAFolderIsGoneFromTidhold_TellsWhichOne()
    {
        using var engine = await LostInTidholdAsync();

        var asked = await engine.RunAsync();

        asked.Pending.Should().BeEquivalentTo(new PendingDeletions(asked.NeedsAgreement, asked.NeedsAgreement, ["Work"], CanLeaveOut: true) { PlacesInTidhold = ["Work"] });
        asked.NeedsAgreement.Should().Be(Files + 2, "the folder and the one below it count too");
    }

    [Fact]
    public async Task Round_WhenAFolderIsGoneFromTheComputer_TellsThatSide()
    {
        using var engine = await SynchronisedAsync();
        Directory.Delete(engine.PathOf("Work"), recursive: true);

        var asked = await engine.RunAsync();

        asked.Pending.Should().BeEquivalentTo(new { LostInTidhold = 0, Places = new[] { "Work" }, CanLeaveOut = true });
    }

    // The user had to guess which files were where.
    [Fact]
    public async Task Round_WhenBothSidesLostFiles_TellsTheNumberAndThePlacesOfEach()
    {
        using var engine = await SynchronisedAsync(new SyncSettings { SettleTime = TimeSpan.Zero, MaximumDeletions = Files });
        for (var number = 0; number < Files; number++)
        {
            engine.Write($"Photos/{number}.jpg", "photo");
        }

        await engine.RunAsync();
        Directory.Delete(engine.PathOf("Work"), recursive: true);
        foreach (var path in engine.Server.Entries.Keys.Where(path => path.StartsWith("Photos", StringComparison.Ordinal)).ToList())
        {
            engine.Server.Entries.Remove(path);
            engine.Server.Journal.Add(path);
        }

        var asked = await engine.RunAsync();

        (asked.Pending?.ReadSides() ?? []).Should().BeEquivalentTo([new LostSide(IsTidhold: true, Files + 1, 1, ["Photos"]), new LostSide(IsTidhold: false, Files + 2, 1, ["Work"])]);
    }

    [Fact]
    public async Task Round_WhenTheFilesAreKept_LeavesTheFolderOutAndTouchesNothing()
    {
        using var engine = await LostInTidholdAsync();
        var kept = new List<string>();
        engine.Round.OnLeftOut = (more, _) =>
        {
            kept.AddRange(more.Paths);
            return Task.CompletedTask;
        };

        var answered = await AnswerAsync(engine, DeletionChoice.LeaveOut);
        engine.Write("Work/new.txt", "written later");
        var after = await engine.RunAsync();

        answered.Should().BeEquivalentTo(new { NeedsAgreement = 0, RunAgain = true });
        after.NeedsAgreement.Should().Be(0);
        kept.Should().Equal("Work");
        engine.Read().Should().HaveCount(Files + 2);
        engine.Server.Entries.Keys.Should().Equal("other.txt");
    }

    [Fact]
    public async Task Round_WhenTheFilesAreKeptAfterTheComputerLostThem_LeavesThemInTidhold()
    {
        using var engine = await SynchronisedAsync();
        Directory.Delete(engine.PathOf("Work"), recursive: true);

        await AnswerAsync(engine, DeletionChoice.LeaveOut);
        await engine.RunAsync();

        engine.Server.Entries.Should().HaveCount(Files + 3);
        Directory.Exists(engine.PathOf("Work")).Should().BeFalse();
    }

    [Fact]
    public async Task Round_WhenTheFilesArePutBackInTidhold_SendsThemAgain()
    {
        using var engine = await LostInTidholdAsync();

        await AnswerAsync(engine, DeletionChoice.PutBack);
        await engine.RunAsync();

        engine.Server.Entries.Should().ContainKey("Work/sub/0.txt").And.HaveCount(Files + 3);
        engine.Read().Should().HaveCount(Files + 1);
    }

    [Fact]
    public async Task Round_WhenTheFilesArePutBackOnTheComputer_DownloadsThemAgain()
    {
        using var engine = await SynchronisedAsync();
        Directory.Delete(engine.PathOf("Work"), recursive: true);

        await AnswerAsync(engine, DeletionChoice.PutBack);
        await engine.RunAsync();

        engine.Read().Should().ContainKey("Work/sub/0.txt").And.HaveCount(Files + 1);
        engine.Server.Entries.Should().HaveCount(Files + 3);
    }

    [Theory]
    [InlineData(DeletionChoice.LeaveOut)]
    [InlineData(DeletionChoice.PutBack)]
    internal async Task Round_WhenMoreIsGoneThanAnnounced_AsksAgainWhateverTheAnswer(DeletionChoice choice)
    {
        using var engine = await LostInTidholdAsync();

        var asked = await engine.Round.RunAsync(new DeletionAnswer(choice, Files), Token);

        asked.Should().BeEquivalentTo(new { NeedsAgreement = Files + 2, RunAgain = false });
        engine.Folder.Excluded.Should().BeEmpty();
    }

    [Theory]
    [InlineData(DeletionChoice.DeleteToo)]
    [InlineData(DeletionChoice.LeaveOut)]
    [InlineData(DeletionChoice.PutBack)]
    internal async Task Round_WhenAsManyOthersAreGone_AsksAgainWhateverTheAnswer(DeletionChoice choice)
    {
        using var engine = await LostInTidholdAsync();
        var shown = new PendingDeletions(Files + 2, Files + 2, ["Notes"], CanLeaveOut: true);

        var asked = await engine.Round.RunAsync(new DeletionAnswer(choice, Files + 2, shown), Token);

        asked.Should().BeEquivalentTo(new { NeedsAgreement = Files + 2, RunAgain = false });
        engine.Folder.Excluded.Should().BeEmpty();
        engine.Read().Should().HaveCount(Files + 1);
    }

    [Fact]
    public async Task Round_WhenTheOtherSideLostTheFiles_AsksAgain()
    {
        using var engine = await LostInTidholdAsync();
        var shown = new PendingDeletions(Files + 2, LostInTidhold: 0, ["Work"], CanLeaveOut: true);

        var asked = await engine.Round.RunAsync(new DeletionAnswer(DeletionChoice.DeleteToo, Files + 2, shown), Token);

        asked.NeedsAgreement.Should().Be(Files + 2);
    }

    [Fact]
    public async Task Round_WhenAnAnswerIsAboutFilesThatCameBack_TreatsTheOthersAsUsual()
    {
        using var engine = await SynchronisedAsync();
        File.Delete(engine.PathOf("other.txt"));
        var shown = new PendingDeletions(Files, Files, ["Work"], CanLeaveOut: true);

        await engine.Round.RunAsync(new DeletionAnswer(DeletionChoice.LeaveOut, Files, shown), Token);

        engine.Folder.Excluded.Should().BeEmpty();
        engine.Server.Entries.Should().NotContainKey("other.txt");
    }

    [Fact]
    public async Task Round_WhenANewFileStandsInTheLostFolder_StillLeavesOutTheWholeFolder()
    {
        using var engine = await LostInTidholdAsync();
        engine.Write("Work/new.txt", "written meanwhile");

        var asked = await engine.RunAsync();
        await AnswerAsync(engine, DeletionChoice.LeaveOut);
        await engine.RunAsync();

        asked.Pending.Should().BeEquivalentTo(new { Places = new[] { "Work" } });
        engine.Server.Entries.Keys.Should().Equal("other.txt");
    }

    [Fact]
    public async Task Round_WhenTooManyPlacesAreGone_DoesNotOfferToLeaveThemOut()
    {
        using var engine = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, MaximumPlacesLeftOut = 5 });
        foreach (var number in Enumerable.Range(0, Files))
        {
            engine.Write($"{number}.txt", $"content {number}");
        }

        await engine.RunAsync();
        engine.Server.Entries.Clear();

        var asked = await engine.RunAsync();
        var refused = await AnswerAsync(engine, DeletionChoice.LeaveOut);

        asked.Pending.Should().BeEquivalentTo(new { Count = Files, CanLeaveOut = false });
        refused.NeedsAgreement.Should().Be(Files);
        engine.Read().Should().HaveCount(Files);
    }

    [Fact]
    public async Task Round_WhenAFolderWasEmptiedOfManyFiles_TellsTheFolder()
    {
        using var engine = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, MaximumPlacesLeftOut = 5 });
        engine.Write("other.txt", "stays");
        foreach (var number in Enumerable.Range(0, Files))
        {
            engine.Write($"Work/{number}.txt", $"content {number}");
        }

        await engine.RunAsync();
        foreach (var path in engine.Server.Entries.Keys.Where(path => path.StartsWith("Work/", StringComparison.Ordinal)).ToList())
        {
            engine.Server.Entries.Remove(path);
        }

        engine.Server.Journal.Add("Work");

        var asked = await engine.RunAsync();

        asked.Pending.Should().BeEquivalentTo(new { Count = Files, Places = new[] { "Work" }, CanLeaveOut = true });
    }

    [Fact]
    public async Task Round_WhenAFileFollowedAloneIsGone_CanOnlyPutItBackOrDeleteIt()
    {
        using var engine = new EngineFixture(files: ["base.kdbx"]);
        engine.Server.Put("base.kdbx", "secrets");
        await engine.RunAsync();
        engine.Server.Entries.Clear();

        var asked = await engine.RunAsync();
        await AnswerAsync(engine, DeletionChoice.PutBack);
        await engine.RunAsync();

        asked.Pending.Should().BeEquivalentTo(new { Places = new[] { "base.kdbx" }, CanLeaveOut = false });
        engine.Server.Entries.Should().ContainKey("base.kdbx");
        engine.Read().Should().ContainKey("base.kdbx");
    }

    private static async Task<EngineFixture> SynchronisedAsync(SyncSettings? settings = null)
    {
        var engine = new EngineFixture(settings: settings);
        engine.Write("other.txt", "stays");
        foreach (var number in Enumerable.Range(0, Files))
        {
            engine.Write($"Work/sub/{number}.txt", $"content {number}");
        }

        await engine.RunAsync();
        return engine;
    }

    private static async Task<EngineFixture> LostInTidholdAsync()
    {
        var engine = await SynchronisedAsync();
        foreach (var path in engine.Server.Entries.Keys.Where(path => path.StartsWith("Work", StringComparison.Ordinal)).ToList())
        {
            engine.Server.Entries.Remove(path);
        }

        engine.Server.Journal.Add("Work");
        return engine;
    }

    private static async Task<SyncResult> AnswerAsync(EngineFixture engine, DeletionChoice choice)
    {
        var asked = await engine.RunAsync();
        return await engine.Round.RunAsync(new DeletionAnswer(choice, asked.NeedsAgreement), Token);
    }
}
