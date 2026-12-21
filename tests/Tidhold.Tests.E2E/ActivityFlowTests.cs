using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The activity feed: a folder shared with an account shows on its badge and in its Activity screen (ADR 0034).</summary>
public sealed class ActivityFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Activity_WhenAFolderIsSharedWithTheUser_ShowsTheBadgeAndTheEntry()
    {
        var userName = $"amy{Guid.NewGuid():N}"[..12];
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var folder = $"news-{Guid.NewGuid():N}"[..13];
        var owner = await FilesPage.OpenAsync(await fixture.GetAdministratorPageAsync(), fixture.BaseAddress);
        await owner.CreateFolderAsync(folder);

        await owner.ShareAsync(folder, userName, "Can view");
        await page.ReloadAsync();
        var activity = await ActivityPage.OpenFromNavigationAsync(page, unread: 1);

        await Expect(activity.Entries).ToHaveCountAsync(1);
        await Expect(activity.Entries.First).ToContainTextAsync($"{TidholdE2EFixture.AdministratorDisplayName} shared {folder} with you.");
        await Expect(ActivityPage.NavigationWithoutUnread(page)).ToBeVisibleAsync();
    }
}
