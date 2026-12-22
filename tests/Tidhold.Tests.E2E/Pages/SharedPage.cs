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

    public ILocator Links => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Public links" });

    public async Task RevokeLinkAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Revoke the link to {name}", Exact = true }).ClickAsync();
        await ConfirmAsync("Revoke");
        await Assertions.Expect(Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Revoke the link to {name}", Exact = true })).ToHaveCountAsync(0);
    }

    public async Task<FilesPage> OpenIncomingAsync(string name)
    {
        await Incoming.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Shared folder" })).ToBeVisibleAsync();
        return new FilesPage(Page);
    }
}
