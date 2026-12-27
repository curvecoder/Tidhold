using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The lists of files and folders shared with the user and by the user.</summary>
public sealed class SharedPage(IPage page) : BasePage(page)
{
    public ILocator Incoming => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Shared with you" });

    public static async Task<SharedPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/shared").ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Shared", Exact = true })).ToBeVisibleAsync();
        return new SharedPage(page);
    }

    public Task<FilesPage> OpenIncomingAsync(string name) => OpenIncomingAsync(name, "Shared folder");

    /// <summary>Opens a share of one file, which shows that file alone.</summary>
    public Task<FilesPage> OpenIncomingFileAsync(string name) => OpenIncomingAsync(name, "Shared file");

    private async Task<FilesPage> OpenIncomingAsync(string name, string heading)
    {
        await Incoming.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = heading })).ToBeVisibleAsync();
        return new FilesPage(Page);
    }
}
