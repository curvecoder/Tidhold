using AwesomeAssertions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Tests;

/// <summary>The bound on Argon2id computations running at once, which keeps a burst of sign-ins within memory (ADR 0043).</summary>
public sealed class PasswordHashingGateTests
{
    private static readonly TimeSpan LongWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(50);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RunAsync_WhenEverySlotIsTaken_WaitsUntilOneIsFree()
    {
        var gate = Gate(slots: 2, LongWait);
        var first = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var holders = new[] { gate.RunAsync(() => first.Task, Token), gate.RunAsync(() => second.Task, Token) };

        var third = gate.RunAsync(() => Task.FromResult(3), Token);
        await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
        var waitedWhileTaken = !third.IsCompleted;
        first.SetResult(1);

        waitedWhileTaken.Should().BeTrue();
        (await third).Should().Be(3);
        second.SetResult(2);
        (await Task.WhenAll(holders)).Should().Equal(1, 2);
    }

    [Fact]
    public async Task RunAsync_WhenTheWaitRunsOut_ThrowsBusyWithTheWaitAsRetryAfter()
    {
        var gate = Gate(slots: 1, TimeSpan.FromMilliseconds(1500));
        var holder = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = gate.RunAsync(() => holder.Task, Token);

        var overflow = () => gate.RunAsync(() => Task.FromResult(2), Token);

        (await overflow.Should().ThrowAsync<PasswordHashingBusyException>()).Which.RetryAfter.Should().Be(TimeSpan.FromSeconds(2));
        holder.SetResult(1);
        await held;
    }

    [Fact]
    public async Task RunAsync_WhenTheWaitWasSpentBeforehand_ThrowsBusyWithoutWaitingAgain()
    {
        var clock = new FakeTimeProvider();
        var gate = new PasswordHashingGate(Options.Create(new PasswordStorageOptions { MaximumConcurrentHashes = 1, MaximumHashWait = LongWait }), clock);
        var holder = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = gate.RunAsync(() => holder.Task, Token);
        var wait = gate.StartWait();
        clock.Advance(LongWait);

        var overflow = gate.RunAsync(() => Task.FromResult(2), wait, Token);
        var answeredAtOnce = await Task.WhenAny(overflow, Task.Delay(TimeSpan.FromSeconds(5), Token)) == overflow;

        answeredAtOnce.Should().BeTrue("the time spent before the hash, in the locks of the address and the account, counts");
        await ((Func<Task<int>>)(() => overflow)).Should().ThrowAsync<PasswordHashingBusyException>();
        holder.SetResult(1);
        await held;
    }

    [Fact]
    public async Task RunAsync_WhenCalledFromAThreadPoolThread_ComputesOutsideTheThreadPool()
    {
        var gate = Gate(slots: 1, LongWait);

        var onPoolThread = await Task.Run(() => gate.RunAsync(() => Task.FromResult(Thread.CurrentThread.IsThreadPoolThread), Token), Token);

        onPoolThread.Should().BeFalse("a computation holds its thread for tens of milliseconds, and the pool of a one-processor server has two");
    }

    [Fact]
    public async Task RunAsync_WhenTheRequestIsCancelledWhileWaiting_StopsWaiting()
    {
        var gate = Gate(slots: 1, LongWait);
        var holder = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = gate.RunAsync(() => holder.Task, Token);
        using var aborted = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var waiting = gate.RunAsync(() => Task.FromResult(2), aborted.Token);
        await aborted.CancelAsync();

        await ((Func<Task<int>>)(() => waiting)).Should().ThrowAsync<OperationCanceledException>();
        holder.SetResult(1);
        await held;
    }

    [Fact]
    public async Task Run_WhenCalledInsideRunAsync_UsesTheSlotAlreadyTaken()
    {
        var gate = Gate(slots: 1, ShortWait);

        var result = await gate.RunAsync(() => Task.FromResult(gate.Run(() => 7) + gate.Run(() => 8)), Token);

        result.Should().Be(15);
    }

    [Fact]
    public async Task Run_WhenEverySlotIsTaken_ThrowsBusyAfterTheWait()
    {
        var gate = Gate(slots: 1, ShortWait);
        var holder = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = gate.RunAsync(() => holder.Task, Token);

        Func<Task<int>> overflow = () => Task.Run(() => gate.Run(() => 2), Token);

        await overflow.Should().ThrowAsync<PasswordHashingBusyException>();
        holder.SetResult(1);
        await held;
    }

    [Fact]
    public async Task RunAsync_WhenTheWorkFails_FreesItsSlot()
    {
        var gate = Gate(slots: 1, ShortWait);

        var failing = () => gate.RunAsync<int>(() => throw new InvalidOperationException("hash failed"), Token);
        await failing.Should().ThrowAsync<InvalidOperationException>();

        (await gate.RunAsync(() => Task.FromResult(1), Token)).Should().Be(1);
    }

    private static PasswordHashingGate Gate(int slots, TimeSpan wait) =>
        new(Options.Create(new PasswordStorageOptions { MaximumConcurrentHashes = slots, MaximumHashWait = wait }), TimeProvider.System);
}
