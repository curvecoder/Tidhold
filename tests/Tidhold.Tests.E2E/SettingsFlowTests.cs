using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The settings tab of the administration (ADR 0024).</summary>
public sealed class SettingsFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    private const string Retention = "Tidhold:Trash:RetentionDays";

    [Fact]
    public async Task ChangeSetting_WhenSavedThenReset_ShowsWhereTheValueComesFrom()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Settings");

        await administration.ChangeSettingAsync(Retention, "45");
        await Expect(administration.Setting(Retention)).ToContainTextAsync("Changed here");
        await administration.Setting(Retention).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Reset" }).ClickAsync();

        await Expect(administration.Setting(Retention)).Not.ToContainTextAsync("Changed here");
        await Expect(administration.Setting(Retention).GetByLabel(Retention, new LocatorGetByLabelOptions { Exact = true })).ToHaveValueAsync("30");
    }

    [Fact]
    public async Task Settings_WhenASettingOpensTheServer_ShowItAsSettingsFileOnly()
    {
        var page = await fixture.GetAdministratorPageAsync();

        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Settings");

        await Expect(administration.Setting("Tidhold:ReverseProxy:KnownProxies")).ToContainTextAsync("Settings file only");
    }

    [Fact]
    public async Task ChangeSetting_WhenTheValueIsRefused_ShowsTheReason()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Settings");

        await administration.ChangeSettingAsync("Tidhold:RateLimiting:PermitLimit", "0");

        await Expect(page.GetByText("PermitLimit must be greater than zero")).ToBeVisibleAsync();
    }
}
