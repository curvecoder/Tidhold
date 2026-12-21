using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>
/// The music player against a real server: songs play in a bar that stays on every page. Each test works in its own folder
/// of the administrator's home, and stops the music at its end, since the tests share one page.
/// </summary>
public sealed class PlayerFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Play_WhenTheUserOpensAnotherPage_KeepsPlayingUntilStopped()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("morning.wav", Tone.Wav(seconds: 6));
        var player = new MusicPlayer(files.Page);

        await files.FileLink("morning.wav").ClickAsync();
        await player.WaitUntilPlayingAsync("morning.wav");
        await Expect(files.Viewer).ToHaveCountAsync(0);
        await files.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Trash" }).ClickAsync();
        await Expect(files.Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Trash" })).ToBeVisibleAsync();

        await Expect(player.Bar).ToContainTextAsync("morning.wav");
        var before = await player.CurrentTimeAsync();
        await player.WaitUntilPlayingAsync("morning.wav", before + 0.3);
        await player.StopAsync();
        (await player.IsPausedAsync()).Should().BeTrue();
        (await player.SourceAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task PlayFolder_WhenNextIsPressed_PlaysTheSecondSong()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("one.wav", Tone.Wav(seconds: 6));
        await files.UploadAsync("notes.txt", [1]);
        await files.UploadAsync("two.wav", Tone.Wav(seconds: 6, frequency: 660));
        var player = new MusicPlayer(files.Page);

        await files.PlayFolderFromAsync("one.wav");
        await player.WaitUntilPlayingAsync("one.wav");
        await Expect(player.Bar).ToContainTextAsync("1 of 2");
        await player.NextAsync();

        await player.WaitUntilPlayingAsync("two.wav");
        await Expect(player.Bar).ToContainTextAsync("two.wav");
        await Expect(player.Button("Next song")).ToBeDisabledAsync();
        await player.StopAsync();
    }

    [Fact]
    public async Task PlayFolder_WhenASongEnds_PlaysTheNextOne()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("short.wav", Tone.Wav(seconds: 1));
        await files.UploadAsync("then.wav", Tone.Wav(seconds: 6, frequency: 660));
        var player = new MusicPlayer(files.Page);

        await files.PlayFolderFromAsync("short.wav");

        await player.WaitUntilPlayingAsync("then.wav");
        await Expect(player.Bar).ToContainTextAsync("2 of 2");
        await player.StopAsync();
    }

    [Fact]
    public async Task Enqueue_WhenASongIsAdded_ListsItInTheQueueUntilRemoved()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("first.wav", Tone.Wav(seconds: 6));
        await files.UploadAsync("second.wav", Tone.Wav(seconds: 6, frequency: 660));
        var player = new MusicPlayer(files.Page);
        await files.FileLink("first.wav").ClickAsync();
        await player.WaitUntilPlayingAsync("first.wav");

        await files.EnqueueAsync("second.wav");
        await player.OpenQueueAsync();

        var songs = player.Queue.GetByRole(AriaRole.Listitem);
        await Expect(songs).ToHaveCountAsync(2);
        await Expect(songs.First).ToHaveAttributeAsync("aria-current", "true");
        await Expect(songs.Nth(1)).ToContainTextAsync("second.wav");
        await player.Queue.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove second.wav from the queue" }).ClickAsync();
        await Expect(songs).ToHaveCountAsync(1);
        (await player.IsPausedAsync()).Should().BeFalse();
        await player.StopAsync();
    }

    [Fact]
    public async Task Play_WhenTheScreenIsAPhone_KeepsTheBarInsideTheScreenAndBelowTheList()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("phone.wav", Tone.Wav(seconds: 6));
        var player = new MusicPlayer(files.Page);
        // The tests of this class share one page: its size goes back to what it was for the next test.
        var size = files.Page.ViewportSize ?? throw new InvalidOperationException("The shared page has no viewport size.");
        await files.Page.SetViewportSizeAsync(390, 844);
        try
        {
            await files.FileLink("phone.wav").ClickAsync();
            await player.WaitUntilPlayingAsync("phone.wav");

            var bar = await player.Bar.BoundingBoxAsync() ?? throw new InvalidOperationException("The player bar has no position on the screen.");
            bar.X.Should().BeGreaterThanOrEqualTo(0);
            (bar.X + bar.Width).Should().BeLessThanOrEqualTo(390);
            (bar.Y + bar.Height).Should().BeApproximately(844, 1);
            await Expect(player.Button("Stop the music and close the player")).ToBeInViewportAsync();
            await Expect(player.Seek).ToBeInViewportAsync();

            // Scrolled to the end, the last line of the page shows above the bar instead of under it.
            await files.Page.EvaluateAsync("() => window.scrollTo(0, document.documentElement.scrollHeight)");
            var footer = await files.Page.GetByTestId("server-readiness").BoundingBoxAsync() ?? throw new InvalidOperationException("The footer has no position on the screen.");
            (footer.Y + footer.Height).Should().BeLessThanOrEqualTo(bar.Y);
            await player.StopAsync();
        }
        finally
        {
            await files.Page.SetViewportSizeAsync(size.Width, size.Height);
        }
    }

    private async Task<FilesPage> OpenOwnFolderAsync()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var name = $"music-{Guid.NewGuid():N}";
        var home = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await home.ClearFinishedUploadsAsync();
        await home.CreateFolderAsync(name);
        await home.OpenFolderAsync(name);
        return home;
    }
}
