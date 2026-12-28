using AwesomeAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Tidhold.Sync.Desktop.Desk;

namespace Tidhold.Sync.Desktop.Tests;

public sealed class DeskTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-desk-");
    private readonly string _key = @"Software\TidholdTests\" + Guid.NewGuid().ToString("N");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SessionStart_WhenTurnedOnAndOff_FollowsTheChoice()
    {
        var start = new SessionStart(Path.Combine(_place.FullName, "a program"), _place.FullName, _key);
        start.IsOn.Should().BeFalse();

        start.Set(isOn: true);
        start.IsOn.Should().BeTrue();

        start.Set(isOn: false);
        start.IsOn.Should().BeFalse();
        start.Set(isOn: false);
    }

    [Fact]
    public async Task SingleInstance_WhenStartedAgain_ShowsTheFirstOne()
    {
        var name = "tidhold-test-" + Guid.NewGuid().ToString("N");
        var first = new SingleInstance(name, TimeSpan.FromSeconds(5));
        (await new SingleInstance(name, TimeSpan.FromMilliseconds(100)).ShowOtherAsync(Token)).Should().BeFalse("it is the first one");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var shown = new SemaphoreSlim(0);
        var listening = first.ListenAsync(() => shown.Release(), stop.Token);

        // Many, on a busy computer: one that leaves in the instant before it is waited for was once lost.
        var busy = Enumerable.Range(0, Environment.ProcessorCount * 2).Select(_ => Task.Factory.StartNew(() => SpinWait.SpinUntil(() => stop.IsCancellationRequested), TaskCreationOptions.LongRunning)).ToList();
        for (var start = 0; start < 300; start++)
        {
            (await first.ShowOtherAsync(Token)).Should().BeTrue();
            (await shown.WaitAsync(TimeSpan.FromSeconds(5), Token)).Should().BeTrue("each start shows the window");
        }

        await stop.CancelAsync();
        await listening;
        await Task.WhenAll(busy);
    }

    [Fact]
    public async Task SingleInstance_WhenAStartLeavesAtOnce_StillAnswersTheNextOnes()
    {
        var name = "tidhold-test-" + Guid.NewGuid().ToString("N");
        var first = new SingleInstance(name, TimeSpan.FromSeconds(5));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var listening = first.ListenAsync(() => throw new IOException("The pipe is broken."), stop.Token);
        await first.ShowOtherAsync(Token);

        (await first.ShowOtherAsync(Token)).Should().BeTrue();

        await stop.CancelAsync();
        await listening;
    }

    [Fact]
    public async Task Journal_WhenItIsLongEnough_StartsAgainAndKeepsTheOneBefore()
    {
        var file = Path.Combine(_place.FullName, "logs", "journal.log");
        using var journal = new JournalFile(file, maximumBytes: 10, TimeProvider.System);
        var logger = journal.CreateLogger("Test");

        logger.LogInformation("not kept");
        logger.LogWarning("first");
        logger.LogError(new IOException("disk"), "second");

        (await File.ReadAllTextAsync(Path.ChangeExtension(file, ".1.log"), Token)).Should().Contain("first").And.NotContain("not kept");
        (await File.ReadAllTextAsync(file, Token)).Should().Contain("second").And.Contain("disk");
    }

    public void Dispose()
    {
        _place.Delete(recursive: true);
        if (OperatingSystem.IsWindows())
        {
            Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        }
    }
}
