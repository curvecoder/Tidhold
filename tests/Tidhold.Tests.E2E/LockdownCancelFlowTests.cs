using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>A confirmation cancelled while the server checks it starts nothing. In a fixture of its own, since the check marks the session.</summary>
public sealed class LockdownCancelFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Lift_WhenTheWindowIsCancelledDuringTheCheck_LeavesTheServerInLockdown()
    {
        var page = await fixture.GetAdministratorPageAsync();
        await fixture.StoreLockdownAsync();
        await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        var banner = page.GetByRole(AriaRole.Alert).Filter(new LocatorFilterOptions { HasText = "The server is in lockdown" });
        await banner.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Lift the lockdown", Exact = true }).ClickAsync();
        await using var check = await HeldRequests.OfAsync(page, "**/api/admin/reauthentication", "POST");
        var dialog = page.GetByRole(AriaRole.Dialog);
        await Expect(dialog).ToContainTextAsync("confirm with your passkey");
        await dialog.GetByLabel("Password").FillAsync(fixture.AdministratorPassword);
        await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirm" }).ClickAsync();
        while (check.Count == 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.Current.CancellationToken);
        }

        await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel" }).ClickAsync();
        var lifts = 0;
        page.Request += (_, request) => lifts += string.Equals(request.Method, "DELETE", StringComparison.Ordinal) ? 1 : 0;
        var answered = page.WaitForResponseAsync("**/api/admin/reauthentication");
        check.Release();
        await answered;

        // Leaves the page the time to go on, as it did before.
        await page.EvaluateAsync("() => new Promise(resolve => setTimeout(resolve, 500))");

        Assert.Equal(0, lifts);
        await Expect(banner).ToBeVisibleAsync();
    }
}
