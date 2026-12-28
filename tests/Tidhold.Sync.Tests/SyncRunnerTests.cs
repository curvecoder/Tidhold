using System.Collections.Concurrent;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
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
        Directory.Delete(fixture.Root, recursive: true);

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
        Directory.Delete(fixture.Root, recursive: true);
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
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (!isTrue())
        {
            await Task.Delay(20, limit.Token);
        }
    }
}
