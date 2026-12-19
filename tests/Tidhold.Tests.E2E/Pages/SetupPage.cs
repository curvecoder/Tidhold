using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class SetupPage(IPage page) : BasePage(page)
{
    public async Task CreateAdministratorAsync(string setupCode, string userName, string displayName, string password)
    {
        await Page.GetByLabel("Setup code").FillAsync(setupCode);
        await Page.GetByLabel("User name").FillAsync(userName);
        await Page.GetByLabel("Display name").FillAsync(displayName);
        await Page.GetByLabel("Password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create the administrator" }).ClickAsync();
    }
}
