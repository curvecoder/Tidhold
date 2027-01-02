using System.Collections.Concurrent;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>When rounds run, and what the user is told.</summary>
public sealed class SyncRunnerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Run_WhenAFileIsWritten_SendsItWithoutWaitingForTheInterval()
    {
        using var fixture = new EngineFixture();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var states = new ConcurrentQueue<SyncState>();
        var running = Runner(fixture, status => states.Enqueue(status.State)).RunAsync(stop.Token);

        // The interval is five minutes: only the signal of the folder can explain a transfer within seconds.
        await UntilAsync(() => states.Contains(SyncState.UpToDate));
        fixture.Write("a.txt", "one");
        await UntilAsync(() => fixture.Server.Entries.ContainsKey("a.txt"));
        await stop.CancelAsync();
        await Task.WhenAny(running);

        running.IsCompleted.Should().BeTrue();
    }

    // The user settled it while the files were sent: told again, it asked about a version that was already in the trash.
    [Fact]
    public async Task RunOnce_WhenAConflictIsEndedDuringTheRound_DoesNotTellOfItAgain()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "computer");
        fixture.Server.Put("a.txt", "server");
        await fixture.RunAsync();
        var conflict = (await fixture.RunAsync()).Conflicts.Should().ContainSingle().Subject;
        var told = new List<SyncStatus>();
        fixture.Write("later.txt", "sent by this round");
        var isEnded = false;
        fixture.Server.Meanwhile = () => isEnded = fixture.Folder.EndConflict(conflict, keepCopy: false);

        await Runner(fixture, told.Add).RunOnceAsync(Token);

        isEnded.Should().BeTrue();
        fixture.Server.Entries.Should().ContainKey("later.txt");
        told[^1].Conflicts.Should().BeEmpty();
        told[^1].ConflictStamps.Should().BeEmpty();
    }

    [Fact]
    public async Task Run_WhenTheFolderWentAwayAndCameBack_StillSeesItsChangesAtOnce()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, RetryDelay = TimeSpan.FromMilliseconds(100) });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var last = SyncState.Starting;
        var runner = Runner(fixture, status => last = status.State);
        var running = runner.RunAsync(stop.Token);
        await UntilAsync(() => last == SyncState.UpToDate);
        var backup = fixture.BackUp();
        fixture.DeleteRoot();

        // Linux does not tell that the watched folder itself went: the next round finds out, within the interval.
        runner.Signal();
        await UntilAsync(() => last == SyncState.FolderUnavailable && !Directory.Exists(fixture.Root));

        EngineFixture.CopyFolder(backup, fixture.Root);
        await UntilAsync(() => last == SyncState.UpToDate);
        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        fixture.Write("a.txt", "one");

        // The interval is five minutes.
        await UntilAsync(() => fixture.Server.Entries.ContainsKey("a.txt"));
        await stop.CancelAsync();
        await Task.WhenAny(running);

        fixture.Server.Entries["a.txt"].Content.Should().Be("one");
    }

    [Fact]
    public async Task Run_WhenTheDiskIsPluggedInAfterTheStart_SeesItsChangesAtOnce()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, RetryDelay = TimeSpan.FromMilliseconds(100) });
        var backup = fixture.BackUp();
        fixture.DeleteRoot();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var last = SyncState.Starting;
        var running = Runner(fixture, status => last = status.State).RunAsync(stop.Token);
        await UntilAsync(() => last == SyncState.FolderUnavailable);

        EngineFixture.CopyFolder(backup, fixture.Root);
        await UntilAsync(() => last == SyncState.UpToDate);
        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        fixture.Write("a.txt", "one");

        // The interval is five minutes.
        await UntilAsync(() => fixture.Server.Entries.ContainsKey("a.txt"));
        await stop.CancelAsync();
        await Task.WhenAny(running);

        fixture.Server.Entries["a.txt"].Content.Should().Be("one");
    }

    // Nothing changes on either side before the answer: comparing at each change would keep the computer busy for nothing.
    [Fact]
    public async Task Run_WhileAnAnswerIsAwaited_DoesNotCompareAtEachChange()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, MaximumDeletions = 1 });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var states = new ConcurrentQueue<SyncState>();
        var runner = Runner(fixture, status => states.Enqueue(status.State));
        await DeleteThreeAsync(fixture, runner);
        var running = runner.RunAsync(stop.Token);
        await UntilAsync(() => states.Contains(SyncState.NeedsAgreement));
        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        var before = states.Count;

        fixture.Write("d", "one");
        await Task.Delay(TimeSpan.FromSeconds(2), Token);
        var after = states.Count;
        runner.Answer(new DeletionAnswer(DeletionChoice.DeleteToo, 3));
        await UntilAsync(() => fixture.Server.Entries is { Count: 1 } entries && entries.ContainsKey("d"));
        await stop.CancelAsync();
        await Task.WhenAny(running);

        after.Should().Be(before);
    }

    // A file changed while it was sent calls for another round, which rests first.
    [Fact]
    public async Task Run_WhenARoundCallsForAnother_StillAnswersTheUserAtOnce()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, RestFactor = 1000, MaximumRest = TimeSpan.FromMinutes(4) });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var last = SyncState.Starting;
        var runner = Runner(fixture, status => last = status.State);
        for (var number = 0; number < 300; number++)
        {
            fixture.Write($"{number}/a", "one");
        }

        fixture.Server.Meanwhile = () => fixture.Write("0/a", "changed while it is sent");
        var running = runner.RunAsync(stop.Token);
        await UntilAsync(() => fixture.Server.Entries.Count > 500);
        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        fixture.Server.Meanwhile = null;
        fixture.Write("b", "one");

        await UntilAsync(() =>
        {
            runner.Signal();
            return fixture.Server.Entries.ContainsKey("b");
        });

        await stop.CancelAsync();
        await Task.WhenAny(running);
        last.Should().NotBe(SyncState.Starting);
    }

    // On Linux the empty place of a disk to plug in is a folder too. Watched for good, it would hide the changes of the disk.
    [Fact]
    public async Task Run_WhenTheDiskComesBackOverItsEmptyPlace_SeesItsChanges()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, RetryDelay = TimeSpan.FromMilliseconds(200) });
        fixture.Write("a", "one");
        await fixture.RunAsync();
        var disk = fixture.Root + "-disk";
        Directory.Move(fixture.Root, disk);
        Directory.CreateDirectory(fixture.Root);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var last = SyncState.Starting;
        var running = Runner(fixture, status => last = status.State).RunAsync(stop.Token);
        await UntilAsync(() => last == SyncState.FolderUnavailable);
        Directory.Move(fixture.Root, fixture.Root + "-empty");
        Directory.Move(disk, fixture.Root);
        await UntilAsync(() => last == SyncState.UpToDate);

        fixture.Write("b", "one");

        await UntilAsync(() => fixture.Server.Entries.ContainsKey("b"));
        await stop.CancelAsync();
        await Task.WhenAny(running);
        fixture.Server.Entries.Keys.Should().BeEquivalentTo("a", "b");
    }

    // Another synchronisation program copied the whole folder, with the name another computer had given to its own.
    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef", nameof(SyncState.FolderOfAnother))]
    [InlineData(null, nameof(SyncState.FolderUnavailable))]
    public async Task RunOnce_WhenTheFolderHasAnotherName_TellsWhetherAnotherComputerGaveIt(string? identity, string expected)
    {
        using var fixture = new EngineFixture();
        fixture.Write("a", "one");
        await fixture.RunAsync();
        var file = Path.Combine(fixture.Root, SyncFolder.OwnFolderName, "folder-id");
        if (identity is null)
        {
            File.Delete(file);
        }
        else
        {
            await File.WriteAllTextAsync(file, identity, Token);
        }

        SyncStatus? last = null;
        await Runner(fixture, status => last = status).RunOnceAsync(Token);

        (last?.State.ToString()).Should().Be(expected);
        fixture.Server.Entries.Should().ContainKey("a");
    }

    // A comparison that takes long is not started again at each change, unless the user asks for it.
    [Fact]
    public async Task Run_WhenTheRestIsLong_StillAnswersTheUserAtOnce()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, RestFactor = 1000, MaximumRest = TimeSpan.FromMinutes(4) });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var last = SyncState.Starting;
        var runner = Runner(fixture, status => last = status.State);
        for (var number = 0; number < 300; number++)
        {
            fixture.Write($"{number}/a", "one");
        }

        var running = runner.RunAsync(stop.Token);
        await UntilAsync(() => last == SyncState.UpToDate);
        File.Delete(fixture.PathOf("7/a"));
        await Task.Delay(TimeSpan.FromSeconds(1), Token);
        var isDeletedAlone = !fixture.Server.Entries.ContainsKey("7/a");
        runner.Signal();
        await UntilAsync(() => !fixture.Server.Entries.ContainsKey("7/a"));
        await stop.CancelAsync();
        await Task.WhenAny(running);

        isDeletedAlone.Should().BeFalse();
    }

    // What is new or changed does not wait for the rest between two comparisons, on either side.
    [Fact]
    public async Task Run_WhenTheRestIsLong_StillSendsAndReceivesWhatIsNew()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, RestFactor = 1000, MaximumRest = TimeSpan.FromMinutes(4), MaximumDirectRest = TimeSpan.Zero });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var last = SyncState.Starting;
        var runner = Runner(fixture, status => last = status.State);
        for (var number = 0; number < 300; number++)
        {
            fixture.Write($"{number}/a", "one");
        }

        var running = runner.RunAsync(stop.Token);
        await UntilAsync(() => last == SyncState.UpToDate);
        fixture.Server.Put("there", "added there");
        fixture.Write("here", "added here");
        await UntilAsync(() => fixture.Server.Entries.ContainsKey("here") && fixture.Read().ContainsKey("there"));
        await stop.CancelAsync();
        await Task.WhenAny(running);

        fixture.Server.Entries["here"].Content.Should().Be("added here");
    }

    // An archive that is extracted: some file always has just been written.
    [Fact]
    public async Task Run_WhenFilesNeverStopComing_KeepsARestBetweenTheRounds()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.FromMilliseconds(400) });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var last = SyncState.Starting;
        var running = Runner(fixture, status => last = status.State).RunAsync(stop.Token);
        await UntilAsync(() => last == SyncState.UpToDate);
        var before = fixture.Server.JournalReads;

        for (var number = 0; number < 150; number++)
        {
            fixture.Write($"{number}", "one");
            await Task.Delay(TimeSpan.FromMilliseconds(40), Token);
        }

        var rounds = fixture.Server.JournalReads - before;
        await UntilAsync(() => fixture.Server.Entries.Count == 150);
        await stop.CancelAsync();
        await Task.WhenAny(running);

        rounds.Should().BeLessThan(8);
    }

    // A server that refuses the password would take a try at each change for an attack.
    [Fact]
    public async Task Run_WhenTheServerRefuses_DoesNotTryAgainAtEachChange()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Failure = ServerProblem.SignInRefused;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var states = new ConcurrentQueue<SyncState>();
        var running = Runner(fixture, status => states.Enqueue(status.State)).RunAsync(stop.Token);
        await UntilAsync(() => states.Contains(SyncState.SignInRefused));

        for (var number = 0; number < 5; number++)
        {
            fixture.Write($"{number}", "one");
            await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
        }

        await stop.CancelAsync();
        await Task.WhenAny(running);

        states.Count(state => state == SyncState.SignInRefused).Should().Be(1);
    }

    [Theory]
    [InlineData(ServerProblem.SignInRefused, false)]
    [InlineData(ServerProblem.Unreachable, true)]
    public async Task RunOnce_WhenTheServerFails_WaitsLongerForARefusedPassword(ServerProblem problem, bool isTriedSoon)
    {
        using var fixture = new EngineFixture();
        fixture.Server.Failure = problem;
        var last = new SyncStatus(SyncState.Starting, []);

        var (wait, again) = await Runner(fixture, status => last = status).RunOnceAsync(Token);

        again.Should().BeFalse();
        wait.Should().Be(isTriedSoon ? fixture.Settings.RetryDelay : fixture.Settings.RoundInterval);
        last.State.Should().Be(isTriedSoon ? SyncState.Offline : SyncState.SignInRefused);
    }

    [Fact]
    public async Task RunOnce_WhenManyDeletionsAreAgreedTo_AsksAgainNextTime()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, MaximumDeletions = 1 });
        var last = new SyncStatus(SyncState.Starting, []);
        var runner = Runner(fixture, status => last = status);
        await DeleteThreeAsync(fixture, runner);
        await runner.RunOnceAsync(Token);
        var asked = last;
        runner.Answer(new DeletionAnswer(DeletionChoice.DeleteToo, 3));
        await runner.RunOnceAsync(Token);
        var remaining = fixture.Server.Entries.Count;
        await DeleteThreeAsync(fixture, runner);
        await runner.RunOnceAsync(Token);

        asked.Deletions.Should().Be(3);
        remaining.Should().Be(0);
        last.State.Should().Be(SyncState.NeedsAgreement, "an agreement is for one round only");
        fixture.Server.Entries.Should().HaveCount(3);
    }

    // The window shows that the answer is at work until the round that took it is over.
    [Fact]
    public async Task RunOnce_WhenAnAnswerIsGiven_TellsWhichRoundTookIt()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, MaximumDeletions = 1 });
        var told = new List<SyncStatus>();
        var runner = Runner(fixture, told.Add);
        await DeleteThreeAsync(fixture, runner);
        await runner.RunOnceAsync(Token);
        var answer = new DeletionAnswer(DeletionChoice.DeleteToo, 3);
        var before = told.Count;
        runner.Answer(answer);

        await runner.RunOnceAsync(Token);
        await runner.RunOnceAsync(Token);

        told.Take(before).Should().OnlyContain(status => status.Answered == null);
        told.Skip(before).Select(status => (status.State, status.Answered)).Should().Equal(
            (SyncState.Working, answer), (SyncState.UpToDate, answer), (SyncState.Working, null), (SyncState.UpToDate, null));
    }

    [Fact]
    public async Task RunOnce_WhenTheConnectionIsLostAfterAnAnswer_AppliesItOnceItIsBack()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, MaximumDeletions = 1 });
        var last = new SyncStatus(SyncState.Starting, []);
        var runner = Runner(fixture, status => last = status);
        await DeleteThreeAsync(fixture, runner);
        await runner.RunOnceAsync(Token);
        runner.Answer(new DeletionAnswer(DeletionChoice.DeleteToo, 3));
        fixture.Server.Failure = ServerProblem.Unreachable;
        await runner.RunOnceAsync(Token);
        var offline = last;
        fixture.Server.Failure = null;

        await runner.RunOnceAsync(Token);

        offline.Should().BeEquivalentTo(new { State = SyncState.Offline, Answered = (DeletionAnswer?)null });
        last.State.Should().Be(SyncState.UpToDate);
        fixture.Server.Entries.Should().BeEmpty();
    }

    private static async Task DeleteThreeAsync(EngineFixture fixture, SyncRunner runner)
    {
        string[] names = ["a", "b", "c"];
        foreach (var name in names)
        {
            fixture.Write(name, "content");
        }

        await runner.RunOnceAsync(Token);
        foreach (var name in names)
        {
            File.Delete(fixture.PathOf(name));
        }
    }

    private static SyncRunner Runner(EngineFixture fixture, Action<SyncStatus> onStatus) =>
        new(fixture.Round, fixture.Server, fixture.Folder, fixture.Settings, TimeProvider.System, onStatus, NullLogger<SyncRunner>.Instance);

    private static async Task UntilAsync(Func<bool> isTrue)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);

        // Only a runner that never gets there reaches it: on a busy computer, twenty seconds were not enough for 300 files.
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        while (!isTrue())
        {
            await Task.Delay(20, limit.Token);
        }
    }
}
