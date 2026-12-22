using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The lists of folders shared with the user and by the user.</summary>
public sealed class SharedPage(IPage page) : BasePage(page)
{
    public ILocator Incoming => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Shared with you" });

    public static async Task<SharedPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/shared").ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Shared", Exact = true })).ToBeVisibleAsync();
        return new SharedPage(page);
    }

    public async Task<FilesPage> OpenIncomingAsync(string name)
    {
        await Incoming.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Shared folder" })).ToBeVisibleAsync();
        return new FilesPage(Page);
    }
}
