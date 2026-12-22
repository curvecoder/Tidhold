using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The settings tab of the administration (ADR 0024).</summary>
public sealed class SettingsFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    private const string Retention = "Tidhold:Trash:RetentionDays";
    private const string SearchResults = "Tidhold:Search:MaximumResults";
    private const string PermitLimit = "Tidhold:RateLimiting:PermitLimit";

    [Fact]
    public async Task ChangeSetting_WhenSavedThenReset_ShowsWhereTheValueComesFrom()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Settings");

        await administration.ChangeSettingAsync(SearchResults, "150");
        await Expect(administration.Setting(SearchResults)).ToContainTextAsync("Changed here");
        await administration.Setting(SearchResults).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Reset" }).ClickAsync();
        await administration.ConfirmAsync("Reset");

        await Expect(administration.Setting(SearchResults)).Not.ToContainTextAsync("Changed here");
        await Expect(administration.Setting(SearchResults).GetByLabel(SearchResults, new LocatorGetByLabelOptions { Exact = true })).ToHaveValueAsync("200");
    }

    [Fact]
    public async Task Settings_WhenASettingOpensTheServer_ShowItAsSettingsFileOnly()
    {
        var page = await fixture.GetAdministratorPageAsync();

        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Settings");

        await Expect(administration.Setting("Tidhold:ReverseProxy:KnownProxies")).ToContainTextAsync("Settings file only: decides who reaches the server");
    }

    [Fact]
    public async Task Settings_WhenListed_DescribeEachSetting()
    {
        var page = await fixture.GetAdministratorPageAsync();

        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Settings");

        await Expect(administration.Setting(Retention)).ToContainTextAsync("Days a deleted entry stays in the trash");
    }

    [Fact]
    public async Task ChangeSetting_WhenTheSettingIsSensitive_AsksForThePasswordThenShowsTheReason()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Settings");
        await Expect(administration.Setting(PermitLimit)).ToContainTextAsync("Needs your password");

        await administration.ChangeSettingAsync(PermitLimit, "0");
        await administration.ConfirmWithPasskeyAsync(fixture.AdministratorPassword);

        await Expect(page.GetByText("PermitLimit must be greater than zero")).ToBeVisibleAsync();
    }
}
