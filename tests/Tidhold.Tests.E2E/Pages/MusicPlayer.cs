using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The player bar at the bottom of every page, with its queue, and the audio element it drives.</summary>
public sealed class MusicPlayer(IPage page) : BasePage(page)
{
    private const string Audio = "document.querySelector('[data-testid=player-audio]')";

    public ILocator Bar => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Music player" });

    public ILocator Queue => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Queue" });

    public ILocator Seek => Bar.GetByRole(AriaRole.Slider, new LocatorGetByRoleOptions { Name = "Position in the song" });

    public ILocator Button(string name) => Bar.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = name, Exact = true });

    public Task NextAsync() => Button("Next song").ClickAsync();

    public async Task StopAsync()
    {
        await Button("Stop the music and close the player").ClickAsync();
        await Assertions.Expect(Bar).ToHaveCountAsync(0);
    }

    public async Task OpenQueueAsync()
    {
        await Button("Queue").ClickAsync();
        await Assertions.Expect(Queue).ToBeVisibleAsync();
    }

    /// <summary>Waits until the audio element plays the named file and its position has passed the given second.</summary>
    public Task WaitUntilPlayingAsync(string name, double pastSecond = 0.2) =>
        Page.WaitForFunctionAsync(
            $"([name, past]) => {{ const audio = {Audio}; return audio !== null && !audio.paused && audio.currentTime > past && decodeURIComponent(audio.src).includes(name) }}",
            new object[] { name, pastSecond });

    public Task<double> CurrentTimeAsync() => Page.EvaluateAsync<double>($"() => {Audio}.currentTime");

    public Task<bool> IsPausedAsync() => Page.EvaluateAsync<bool>($"() => {Audio}.paused");

    public Task<string> SourceAsync() => Page.EvaluateAsync<string>($"() => {Audio}.getAttribute('src') ?? ''");
}
