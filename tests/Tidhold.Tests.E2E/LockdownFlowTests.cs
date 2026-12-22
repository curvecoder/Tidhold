using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The lockdown banner of the administration (ADR 0040), in a fixture of its own since a lockdown closes every public link.</summary>
public sealed class LockdownFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Banner_WhenTheServerIsInLockdown_IsShownAndLiftsItAfterThePassword()
    {
        var page = await fixture.GetAdministratorPageAsync();
        await fixture.StoreLockdownAsync();

        var administration = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        var banner = page.GetByRole(AriaRole.Alert).Filter(new LocatorFilterOptions { HasText = "The server is in lockdown" });
        await Expect(banner).ToBeVisibleAsync();
        await banner.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Lift the lockdown", Exact = true }).ClickAsync();
        await administration.ConfirmWithPasskeyAsync(fixture.AdministratorPassword);

        await Expect(banner).ToHaveCountAsync(0);
    }
}
