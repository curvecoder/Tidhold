using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class LinkPage(IPage page) : BasePage(page)
{
    public ILocator Heading => Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Level = 2 });

    public async Task ChoosePasswordAsync(string password)
    {
        await Page.GetByLabel("New password").FillAsync(password);
        await Page.GetByLabel("Repeat the password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save the password" }).ClickAsync();
    }
}
