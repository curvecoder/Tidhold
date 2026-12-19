using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The server page a visitor without an account sees when opening a public link.</summary>
public sealed class PublicLinkPage(IPage page) : BasePage(page)
{
    public ILocator Heading => Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Level = 1 });

    public async Task UnlockAsync(string password)
    {
        await Page.GetByLabel("Password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Open" }).ClickAsync();
    }

    public async Task<byte[]> DownloadAsync()
    {
        var download = await Page.RunAndWaitForDownloadAsync(() => Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Download" }).ClickAsync());
        return await File.ReadAllBytesAsync(await download.PathAsync());
    }
}
