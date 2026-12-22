using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>
/// The administration screen in French on a common laptop width. French labels are longer than English ones, and the
/// administrator of this class switches to French, so it has a server of its own.
/// </summary>
public sealed class AdministrationLayoutTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Administration_WhenFrenchAt1280Pixels_KeepsTheTopBarAndTheTabsOnOneLine()
    {
        var page = await fixture.GetAdministratorPageAsync();
        await page.SetViewportSizeAsync(1280, 800);
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);
        await account.ChooseLanguageAsync("Français");
        await page.ReloadAsync();

        await page.GotoAsync(new Uri(fixture.BaseAddress, "#/admin").ToString());
        var tabs = page.GetByRole(AriaRole.Tablist).GetByRole(AriaRole.Tab);
        await Expect(tabs.First).ToHaveTextAsync("Utilisateurs");
        var accountButton = page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = TidholdE2EFixture.AdministratorDisplayName, Exact = true });
        var topBar = await page.GetByRole(AriaRole.Banner).BoundingBoxAsync();
        var avatar = await accountButton.BoundingBoxAsync();
        var tops = new List<float>();
        foreach (var tab in await tabs.AllAsync())
        {
            tops.Add((await tab.BoundingBoxAsync())?.Y ?? -1);
        }

        topBar.Should().NotBeNull();
        avatar.Should().NotBeNull();
        topBar.Height.Should().BeLessThan(2 * avatar.Height, "the search field and the account button share one line");
        tops.Should().AllSatisfy(top => top.Should().BeApproximately(tops[0], 1f, "every tab sits on the first line"));
    }
}
