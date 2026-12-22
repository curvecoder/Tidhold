using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The interface language: the browser's by default, the account's when chosen (ADR 0025).</summary>
public sealed class LanguageFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Home_WhenTheBrowserIsInFrench_ShowsTheInterfaceInFrench()
    {
        await using var context = await fixture.NewContextAsync("fr-FR");
        var page = await context.NewPageAsync();

        await page.GotoAsync(fixture.BaseAddress.ToString());

        await Expect(page.GetByTestId("server-readiness")).ToHaveTextAsync("Serveur prêt");
        await Expect(page.Locator("html")).ToHaveAttributeAsync("lang", "fr");
    }

    [Fact]
    public async Task Account_WhenFrenchIsChosen_ShowsTheInterfaceInFrenchAfterAReload()
    {
        var (context, page) = await fixture.SignInNewUserAsync("louise");
        await using var _ = context;
        var account = await AccountPage.OpenAsync(page, fixture.BaseAddress);

        await account.ChooseLanguageAsync("Français");
        await page.ReloadAsync();

        var navigation = page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Navigation principale" });
        await Expect(navigation.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Mes fichiers" })).ToBeVisibleAsync();
        var menu = await new HeaderBar(page).OpenAccountMenuAsync();
        await Expect(menu.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = "Se déconnecter" })).ToBeVisibleAsync();
    }
}
