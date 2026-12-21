using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The diagnostics tab of the administration.</summary>
public sealed class DiagnosticsFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Diagnostics_WhenOpened_ShowsTheChecksAndTheVersion()
    {
        var page = await fixture.GetAdministratorPageAsync();

        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Diagnostics");

        await Expect(administration.Checks.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "database" })).ToContainTextAsync("Healthy");
        await Expect(page.GetByText("Version", new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync();
        await Expect(page.GetByText("No channel is set")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task DownloadReport_WhenClicked_SavesATextReport()
    {
        var page = await fixture.GetAdministratorPageAsync();
        await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Diagnostics");

        var download = await page.RunAndWaitForDownloadAsync(() => page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Download report" }).ClickAsync());

        download.SuggestedFilename.Should().StartWith("tidhold-diagnostics-");
    }
}
