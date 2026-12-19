using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The file explorer: folders, uploads, downloads, rename, move and delete.</summary>
public sealed class FilesPage(IPage page) : BasePage(page)
{
    public ILocator Table => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Files" });

    public ILocator FolderPath => Page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Folder path" });

    public ILocator Uploads => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Uploads" });

    public static async Task<FilesPage> OpenAsync(IPage page, Uri baseAddress, string path = "")
    {
        var hash = path.Length == 0 ? "#/" : "#/files/" + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
        await page.GotoAsync(new Uri(baseAddress, hash).ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Your files" })).ToBeVisibleAsync();
        return new FilesPage(page);
    }

    public ILocator FolderLink(string name) => Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = $"{name}/", Exact = true });

    public ILocator FileLink(string name) => Table.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true });

    public async Task CreateFolderAsync(string name)
    {
        await Page.GetByLabel("Folder name").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create folder" }).ClickAsync();
        await Assertions.Expect(FolderLink(name)).ToBeVisibleAsync();
    }

    public async Task OpenFolderAsync(string name)
    {
        await FolderLink(name).ClickAsync();
        await Assertions.Expect(FolderPath.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true })).ToBeVisibleAsync();
    }

    public Task ChooseFilesAsync(params FilePayload[] files) => Page.GetByLabel("Upload files").SetInputFilesAsync(files);

    public async Task UploadAsync(string name, byte[] content)
    {
        await ChooseFilesAsync(new FilePayload { Name = name, MimeType = "application/octet-stream", Buffer = content });
        await Assertions.Expect(FileLink(name)).ToBeVisibleAsync();
    }

    public async Task<byte[]> DownloadAsync(string name)
    {
        var download = await Page.RunAndWaitForDownloadAsync(() => FileLink(name).ClickAsync());
        var path = await download.PathAsync();
        return await File.ReadAllBytesAsync(path);
    }

    public async Task RenameAsync(string name, string newName)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Rename {name}", Exact = true }).ClickAsync();
        await Page.GetByLabel($"New name for {name}").FillAsync(newName);
        await Table.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Rename", Exact = true }).ClickAsync();
    }

    public async Task MoveAsync(string name, string folder)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Move {name}", Exact = true }).ClickAsync();
        await Page.GetByLabel($"Folder to move {name} to").FillAsync(folder);
        await Table.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Move", Exact = true }).ClickAsync();
    }

    public Task DeleteAsync(string name) =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Delete {name}", Exact = true }).ClickAsync();
}
