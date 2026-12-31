using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;
using Xunit;

namespace Tidhold.Sync.Tests;

/// <summary>What the computer changes in a folder protected in Tidhold is undone here, and never asked of the server (ADR 0076).</summary>
public sealed class ProtectedFolderRoundTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Round_WhenAProtectedFileWasChanged_PutsTheServersVersionBackAndKeepsTheOther()
    {
        using var engine = await SynchronisedAsync();
        engine.Write("Photos/1.jpg", "changed by a program");

        await RunUntilQuietAsync(engine);

        engine.Read()["Photos/1.jpg"].Should().Be("photo 1");
        engine.Read(trash: true).Values.Should().Equal("changed by a program");
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenAProtectedFileWasDeleted_BringsItBack()
    {
        using var engine = await SynchronisedAsync();
        File.Delete(engine.PathOf("Photos/2.jpg"));

        await RunUntilQuietAsync(engine);

        engine.Read()["Photos/2.jpg"].Should().Be("photo 2");
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenAProtectedFileWasRenamed_GivesItItsNameBackWithoutADownload()
    {
        using var engine = await SynchronisedAsync();
        File.Move(engine.PathOf("Photos/1.jpg"), engine.PathOf("Photos/renamed.jpg"));
        engine.Server.Downloads = 0;

        await RunUntilQuietAsync(engine);

        engine.Read().Keys.Should().Contain("Photos/1.jpg").And.NotContain("Photos/renamed.jpg");
        engine.Server.Downloads.Should().Be(0);
        ShouldBeUntouched(engine);
    }

    [Theory]
    [InlineData("Photos", "Pictures")]
    [InlineData("Family", "Relatives")]
    public async Task Round_WhenAFolderThatIsProtectedOrHoldsOneWasRenamed_GivesItItsNameBack(string from, string to)
    {
        using var engine = await SynchronisedAsync("Photos", "Family/Scans");
        Directory.Move(engine.PathOf(from), engine.PathOf(to));
        engine.Server.Downloads = 0;

        await RunUntilQuietAsync(engine);

        Directory.Exists(engine.PathOf(to)).Should().BeFalse();
        engine.Read().Should().HaveCount(Files);
        engine.Server.Downloads.Should().Be(0);
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenOnlyTheCaseOfAProtectedNameWasChanged_GivesItBack()
    {
        using var engine = await SynchronisedAsync();
        File.Move(engine.PathOf("Photos/1.jpg"), engine.PathOf("Photos/1.JPG"));

        await RunUntilQuietAsync(engine);

        engine.Read().Keys.Should().Contain("Photos/1.jpg").And.NotContain("Photos/1.JPG");
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenAFileIsAddedToAProtectedFolder_SendsIt()
    {
        using var engine = await SynchronisedAsync();
        engine.Write("Photos/new/4.jpg", "photo 4");

        await RunUntilQuietAsync(engine);

        engine.Server.Entries["Photos/new/4.jpg"].Content.Should().Be("photo 4");
        engine.Server.WasRefused.Should().BeFalse();
    }

    [Fact]
    public async Task Round_WhenAFileIsMovedIntoAProtectedFolder_MovesItOnTheServerToo()
    {
        using var engine = await SynchronisedAsync();
        File.Move(engine.PathOf("notes.txt"), engine.PathOf("Photos/notes.txt"));

        await RunUntilQuietAsync(engine);

        engine.Server.Entries.Should().ContainKey("Photos/notes.txt").And.NotContainKey("notes.txt");
    }

    [Fact]
    public async Task Round_WhenOnlyTheDateOfAProtectedFileChanged_LeavesTheFileAlone()
    {
        using var engine = await SynchronisedAsync();
        File.SetLastWriteTimeUtc(engine.PathOf("Photos/1.jpg"), DateTime.UtcNow.AddDays(-3));
        engine.Server.Downloads = 0;

        await RunUntilQuietAsync(engine);

        engine.Server.Downloads.Should().Be(0);
        engine.Read(trash: true).Should().BeEmpty();
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenAFolderThatHoldsAProtectedOneIsDeleted_BringsTheProtectedOneBackAlone()
    {
        using var engine = await SynchronisedAsync("Family/Scans");
        Directory.Delete(engine.PathOf("Family"), recursive: true);

        await RunUntilQuietAsync(engine);

        engine.Read().Should().ContainKey("Family/Scans/deed.pdf").And.NotContainKey("Family/letter.txt");
        engine.Server.Entries.Should().ContainKey("Family/Scans/deed.pdf").And.NotContainKey("Family/letter.txt");
        engine.Server.WasRefused.Should().BeFalse();
    }

    [Fact]
    public async Task Round_WhenTheFolderIsUnlocked_SendsTheChange()
    {
        using var engine = await SynchronisedAsync();
        engine.Server.Access = new ServerAccess();
        engine.Write("Photos/1.jpg", "retouched");

        await RunUntilQuietAsync(engine);

        engine.Server.Entries["Photos/1.jpg"].Content.Should().Be("retouched");
    }

    [Fact]
    public async Task Round_WhenTheShareIsReadOnly_LeavesTheChangeOfTheUser()
    {
        using var engine = await SynchronisedAsync();
        engine.Server.Access = engine.Server.Access with { IsReadOnly = true };
        engine.Write("Photos/1.jpg", "my own notes on it");

        var result = await engine.RunAsync();

        engine.Read()["Photos/1.jpg"].Should().Be("my own notes on it");
        result.Problems.Should().ContainSingle(problem => problem.Kind == SyncProblemKind.ReadOnly);
    }

    [Fact]
    public async Task Round_WhenAChangeIsFoundWithoutAComparison_LeavesItToOne()
    {
        using var engine = await SynchronisedAsync();
        engine.Server.IsExact = true;
        await engine.RunAsync();
        engine.Write("Photos/1.jpg", "changed");
        engine.Round.Changes.Note("Photos/1.jpg");

        var direct = await engine.Round.RunAsync(answer: null, RoundScope.Direct, Token);

        direct.NeedsComparison.Should().BeTrue();
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenManyProtectedFilesWereChanged_AsksBeforeItPutsThemBack()
    {
        using var engine = await ManyChangedAsync();

        var asked = await engine.RunAsync();

        asked.Pending.Should().BeEquivalentTo(new { Kind = PendingKind.Protected, Count = Many, LostInTidhold = 0, CanLeaveOut = true });
        asked.NeedsAgreement.Should().Be(Many);
        engine.Read()["Photos/many/0.jpg"].Should().Be("encrypted");
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenTheUserWantsThemBack_PutsThemAllBack()
    {
        using var engine = await ManyChangedAsync();
        await AnswerAsync(engine, DeletionChoice.PutBack);

        await RunUntilQuietAsync(engine);

        engine.Read().Where(file => file.Key.StartsWith("Photos/many/", StringComparison.Ordinal)).Should().HaveCount(Many).And.OnlyContain(file => file.Value.StartsWith("photo ", StringComparison.Ordinal));
        engine.Read(trash: true).Should().HaveCount(Many);
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenTheUserLeavesThemOut_TouchesNeitherSide()
    {
        using var engine = await ManyChangedAsync();
        await AnswerAsync(engine, DeletionChoice.LeaveOut);

        await RunUntilQuietAsync(engine);

        engine.Read()["Photos/many/0.jpg"].Should().Be("encrypted");
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenTheAnswerIsToDelete_AsksAgain()
    {
        using var engine = await ManyChangedAsync();

        var again = await AnswerAsync(engine, DeletionChoice.DeleteToo);

        again.NeedsAgreement.Should().Be(Many);
        engine.Read()["Photos/many/0.jpg"].Should().Be("encrypted");
    }

    [Fact]
    public async Task Round_WhenDeletionsWaitToo_AsksOneQuestionAfterTheOther()
    {
        using var engine = await ManyChangedAsync();
        Directory.Delete(engine.PathOf("Bin"), recursive: true);

        var first = await engine.RunAsync();
        await engine.Round.RunAsync(new DeletionAnswer(DeletionChoice.PutBack, first.NeedsAgreement, first.Pending), Token);
        var second = await engine.RunAsync();
        await engine.Round.RunAsync(new DeletionAnswer(DeletionChoice.DeleteToo, second.NeedsAgreement, second.Pending), Token);
        await RunUntilQuietAsync(engine);

        (first.Pending?.IsProtected, second.Pending?.IsProtected).Should().Be((true, false));
        engine.Read()["Photos/many/0.jpg"].Should().Be("photo 0");
        engine.Server.Entries.Keys.Should().NotContain(path => path.StartsWith("Bin", StringComparison.Ordinal));
        engine.Server.WasRefused.Should().BeFalse();
    }

    [Theory]
    [InlineData("Photos/1.jpg", "Photos/1.JPG")]
    [InlineData("Photos", "photos")]
    [InlineData("Family", "family")]
    public async Task Round_WhenOnlyTheCaseChangedAndTheContentToo_GivesBothBack(string from, string to)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows holds one name whatever its case.");
        using var engine = await SynchronisedAsync("Photos", "Family/Scans");
        Rename(engine, from, to);
        engine.Write("Photos/1.jpg", "changed by a program");
        engine.Write("Family/Scans/new.pdf", "added");

        await RunUntilQuietAsync(engine);

        engine.Read().Should().HaveCount(Files + 1).And.Contain("Photos/1.jpg", "photo 1").And.Contain("Family/Scans/new.pdf", "added");
        engine.Read(trash: true).Values.Should().Equal("changed by a program");
        engine.Server.Entries.Keys.Should().OnlyHaveUniqueItems(path => path.ToUpperInvariant());
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenAnotherFileTookTheNameOfAMovedOne_ComparesAgainAtOnce()
    {
        using var engine = await SynchronisedAsync();
        var date = File.GetLastWriteTimeUtc(engine.PathOf("Photos/1.jpg"));
        File.Delete(engine.PathOf("Photos/1.jpg"));
        engine.Write("Photos/other.jpg", "PHOTO 1");
        File.SetLastWriteTimeUtc(engine.PathOf("Photos/other.jpg"), date);

        var result = await engine.RunAsync();

        result.RunAgain.Should().BeTrue("the other file is still to send");
        await RunUntilQuietAsync(engine);
        engine.Server.Entries.Should().ContainKey("Photos/other.jpg");
        engine.Read()["Photos/1.jpg"].Should().Be("photo 1");
    }

    [Fact]
    public async Task Round_WhenRenamedFilesAreLeftOut_DoesNotSendThemUnderTheirNewNames()
    {
        using var engine = await ManyChangedAsync(rename: true);
        await AnswerAsync(engine, DeletionChoice.LeaveOut);

        await RunUntilQuietAsync(engine);

        engine.Server.Entries.Keys.Should().NotContain(path => path.EndsWith(".locked", StringComparison.Ordinal));
        ShouldBeUntouched(engine);
    }

    [Fact]
    public async Task Round_WhenMoreFilesChangedThanCanBeNamed_OffersToLeaveTheirFolderOut()
    {
        using var engine = await ManyChangedAsync(maximumPlaces: 10);

        var asked = await engine.RunAsync();

        (asked.Pending?.Places).Should().Equal("Photos/many");
        (asked.Pending?.CanLeaveOut).Should().BeTrue();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Round_WhenOnlyTheNumberWasGiven_AppliesTheAnswerToItsOwnQuestion(bool isProtected)
    {
        using var engine = await ManyChangedAsync();
        Directory.Delete(engine.PathOf("Bin"), recursive: true);

        var result = await engine.Round.RunAsync(new DeletionAnswer(DeletionChoice.LeaveOut, 500) { Kind = isProtected ? PendingKind.Protected : PendingKind.Deletions }, Token);

        engine.Folder.Excluded.Should().NotContain(path => path.StartsWith("Bin", StringComparison.Ordinal));
        (result.NeedsAgreement > 0).Should().Be(!isProtected);
    }

    [Fact]
    public async Task Round_WhenTheProtectedFilesNeedNoAnswerAnyMore_DoesNotApplyItToDeletions()
    {
        using var engine = await SynchronisedAsync();
        File.Delete(engine.PathOf("Work/a.txt"));

        await engine.Round.RunAsync(new DeletionAnswer(DeletionChoice.LeaveOut, 500) { Kind = PendingKind.Protected }, Token);

        engine.Folder.Excluded.Should().BeEmpty();
        engine.Server.Entries.Should().NotContainKey("Work/a.txt");
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public async Task Round_AfterAnythingDoneOnTheComputer_LeavesTheProtectedFilesOnBothSides(int seed)
    {
        using var engine = await SynchronisedAsync("Photos", "Family/Scans");
        var random = new Random(seed);
        for (var turn = 0; turn < 4; turn++)
        {
            for (var action = random.Next(1, 6); action > 0; action--)
            {
                Disturb(engine, random);
            }

            await RunUntilQuietAsync(engine);
            ShouldBeUntouched(engine);
            engine.Read().Should().BeEquivalentTo(engine.Server.Entries.Where(entry => entry.Value.Content is not null).ToDictionary(entry => entry.Key, entry => entry.Value.Content, StringComparer.Ordinal), $"both sides agree after seed {seed}");
        }
    }

    public static TheoryData<int> Seeds => [.. Enumerable.Range(1, 60)];

    private const int Files = 8;

    // More than the round may undo without asking.
    private const int Many = 60;

    private static readonly Dictionary<string, string> Protected = new(StringComparer.Ordinal)
    {
        ["Photos/1.jpg"] = "photo 1",
        ["Photos/2.jpg"] = "photo 2",
        ["Photos/2025/3.jpg"] = "photo 3",
        ["Family/Scans/deed.pdf"] = "deed",
    };

    private static void Rename(EngineFixture engine, string from, string to)
    {
        if (File.Exists(engine.PathOf(from)))
        {
            File.Move(engine.PathOf(from), engine.PathOf(to));
            return;
        }

        Directory.Move(engine.PathOf(from), engine.PathOf("between"));
        Directory.Move(engine.PathOf("between"), engine.PathOf(to));
    }

    private static Task<EngineFixture> SynchronisedAsync(params string[] locked) => SynchronisedAsync(new SyncSettings().MaximumPlacesLeftOut, locked);

    private static async Task<EngineFixture> SynchronisedAsync(int maximumPlaces, string[] locked)
    {
        var engine = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, RestFactor = 0, MaximumDeletions = 50, MaximumDeletedPercent = 100, MaximumPlacesLeftOut = maximumPlaces });
        foreach (var (path, content) in Protected)
        {
            engine.Server.Put(path, content);
        }

        foreach (var path in new[] { "notes.txt", "Family/letter.txt", "Work/a.txt", "Work/b.txt" })
        {
            engine.Server.Put(path, path);
        }

        await engine.RunAsync();
        engine.Server.Access = new ServerAccess { Locked = new LockedFolders(locked.Length > 0 ? locked : ["Photos"]) };
        await engine.RunAsync();
        return engine;
    }

    private static async Task<EngineFixture> ManyChangedAsync(bool rename = false, int maximumPlaces = 100)
    {
        var engine = await SynchronisedAsync(maximumPlaces, []);
        for (var file = 0; file < Many; file++)
        {
            engine.Server.Put($"Photos/many/{file}.jpg", $"photo {file}");
            engine.Server.Put($"Bin/{file}.txt", $"text {file}");
        }

        await RunUntilQuietAsync(engine);
        for (var file = 0; file < Many; file++)
        {
            var path = $"Photos/many/{file}.jpg";
            if (rename)
            {
                File.Move(engine.PathOf(path), engine.PathOf(path + ".locked"));
            }
            else
            {
                engine.Write(path, "encrypted");
            }
        }

        return engine;
    }

    private static async Task<SyncResult> AnswerAsync(EngineFixture engine, DeletionChoice choice)
    {
        var asked = await engine.RunAsync();
        return await engine.Round.RunAsync(new DeletionAnswer(choice, asked.NeedsAgreement, asked.Pending), Token);
    }

    private static async Task RunUntilQuietAsync(EngineFixture engine)
    {
        for (var round = 0; round < 12; round++)
        {
            var result = await engine.RunAsync(mayDeleteMany: true);
            if (result is { Done: 0, RunAgain: false, NeedsAgreement: 0 })
            {
                result.Problems.Should().BeEmpty();
                return;
            }
        }

        throw new InvalidOperationException("The rounds never came to an end.");
    }

    private static void ShouldBeUntouched(EngineFixture engine)
    {
        engine.Server.WasRefused.Should().BeFalse("the client does not ask for what is refused");
        engine.Server.Entries.Where(entry => Protected.ContainsKey(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value.Content, StringComparer.Ordinal).Should().BeEquivalentTo(Protected);
    }

    // What a person or a program does to files, anywhere in the folder.
    private static void Disturb(EngineFixture engine, Random random)
    {
        var files = engine.Read().Keys.Order(StringComparer.Ordinal).ToList();
        var folders = Directory.EnumerateDirectories(engine.Root, "*", SearchOption.AllDirectories)
            .Select(folder => Path.GetRelativePath(engine.Root, folder).Replace('\\', '/'))
            .Where(folder => !folder.StartsWith(SyncFolder.OwnFolderName, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
        var place = folders.Count == 0 ? string.Empty : folders[random.Next(folders.Count)] + "/";
        var target = $"{place}made-{random.Next(1000)}";
        switch (random.Next(6))
        {
            case 0 when files.Count > 0:
                engine.Write(files[random.Next(files.Count)], $"changed {random.Next()}");
                break;
            case 1 when files.Count > 0:
                File.Delete(engine.PathOf(files[random.Next(files.Count)]));
                break;
            case 2 when files.Count > 0 && !Path.Exists(engine.PathOf(target)):
                File.Move(engine.PathOf(files[random.Next(files.Count)]), engine.PathOf(target));
                break;
            case 3 when folders.Count > 0:
                var moved = folders[random.Next(folders.Count)];
                if (!target.StartsWith(moved + "/", StringComparison.Ordinal) && !Path.Exists(engine.PathOf(target)))
                {
                    Directory.Move(engine.PathOf(moved), engine.PathOf(target));
                }

                break;
            case 4 when folders.Count > 0:
                Directory.Delete(engine.PathOf(folders[random.Next(folders.Count)]), recursive: true);
                break;
            default:
                engine.Write(target + ".txt", $"new {random.Next()}");
                break;
        }
    }
}
