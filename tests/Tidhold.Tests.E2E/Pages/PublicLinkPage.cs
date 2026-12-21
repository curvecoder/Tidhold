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

    /// <summary>Sends files through a drop link, the way a visitor picks them in the form.</summary>
    public async Task SendAsync(params (string Name, byte[] Content)[] files)
    {
        await Page.GetByLabel("Files", new PageGetByLabelOptions { Exact = true })
            .SetInputFilesAsync(files.Select(file => new FilePayload { Name = file.Name, MimeType = "application/octet-stream", Buffer = file.Content }));
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Send", Exact = true }).ClickAsync();
    }

    public async Task<byte[]> DownloadAsync()
    {
        var download = await Page.RunAndWaitForDownloadAsync(() => Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Download" }).ClickAsync());
        return await File.ReadAllBytesAsync(await download.PathAsync());
    }
}
