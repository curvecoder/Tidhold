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
