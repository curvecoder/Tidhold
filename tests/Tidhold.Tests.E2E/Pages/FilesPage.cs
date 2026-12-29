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

    public ILocator FolderLink(string name) => Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = name, Exact = true });

    public ILocator Thumbnail(string name) => FileLink(name).Locator("img.thumbnail");

    public ILocator PreviewLink(string name) => Table.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = $"Preview {name}", Exact = true });

    public ILocator FileLink(string name) => Table.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true });

    /// <summary>The button that opens the menu to make a folder or upload files.</summary>
    public ILocator NewButton => Page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "New", Exact = true });

    public ILocator NewMenu => Page.GetByRole(AriaRole.Menu);

    public ILocator NewMenuItem(string name) => NewMenu.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = name, Exact = true });

    public async Task OpenNewMenuAsync()
    {
        await NewButton.ClickAsync();
        await Assertions.Expect(NewMenu).ToBeVisibleAsync();
    }

    public async Task CreateFolderAsync(string name)
    {
        await OpenNewMenuAsync();
        await NewMenuItem("New folder").ClickAsync();
        await Page.GetByLabel("Folder name").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create folder" }).ClickAsync();
        await Assertions.Expect(FolderLink(name)).ToBeVisibleAsync();
    }

    /// <summary>Names a new text file from the New menu. The file opens in the editor once created.</summary>
    public async Task NameTextFileAsync(string name)
    {
        await OpenNewMenuAsync();
        await NewMenuItem("New text file").ClickAsync();
        await Page.GetByLabel("File name", new PageGetByLabelOptions { Exact = true }).FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create the file", Exact = true }).ClickAsync();
    }

    /// <summary>Clicks Delete on a row, which asks first in the app's own dialog.</summary>
    public Task AskToDeleteAsync(string name) =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Delete {name}", Exact = true }).ClickAsync();

    public ILocator DeleteButton(string name) => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Delete {name}", Exact = true });

    /// <summary>What the page says of the protected folder it shows.</summary>
    public ILocator Protection => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Folder protection" });

    /// <summary>Protects a folder of the list and confirms.</summary>
    public async Task ProtectAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Protect {name}", Exact = true }).ClickAsync();
        var question = Page.GetByRole(AriaRole.Alertdialog);
        await question.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Protect", Exact = true }).ClickAsync();
        await Assertions.Expect(question).ToHaveCountAsync(0);
    }

    /// <summary>Asks to unlock the folder shown and types the password of an account without a second factor.</summary>
    public async Task UnlockAsync(string password)
    {
        await Protection.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Unlock" }).ClickAsync();
        var dialog = Page.GetByRole(AriaRole.Dialog);
        await dialog.GetByLabel("Password").FillAsync(password);
        await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirm" }).ClickAsync();
    }

    public async Task OpenFolderAsync(string name)
    {
        await FolderLink(name).ClickAsync();
        await Assertions.Expect(FolderPath.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true })).ToBeVisibleAsync();
    }

    /// <summary>
    /// Clears the uploads of earlier tests: the queue belongs to the browser session, which the tests share, so its
    /// counts would otherwise add up from one test to the next.
    /// </summary>
    public async Task ClearFinishedUploadsAsync()
    {
        var clear = Uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Clear finished uploads" });
        if (await clear.IsVisibleAsync())
        {
            await clear.ClickAsync();
        }

        await Assertions.Expect(Uploads).ToHaveCountAsync(0);
    }

    public Task ChooseFilesAsync(params FilePayload[] files) => Page.GetByLabel("Upload files").SetInputFilesAsync(files);

    /// <summary>Picks a folder of the test machine, as the browser's folder picker does.</summary>
    public Task ChooseFolderAsync(string folder) => Page.GetByLabel("Upload a folder").SetInputFilesAsync(folder);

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

    /// <summary>The viewer that shows photos and videos in place. Music plays in the player bar.</summary>
    public ILocator Viewer => Page.GetByRole(AriaRole.Dialog);

    public ILocator Gallery => Page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = "Files as thumbnails" });

    public Task ShowGalleryAsync() => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Gallery", Exact = true }).ClickAsync();

    public Task ShowListAsync() => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "List", Exact = true }).ClickAsync();

    /// <summary>Opens a photo or a video in the viewer and downloads it from there.</summary>
    public async Task<byte[]> DownloadFromViewerAsync(string name)
    {
        await FileLink(name).ClickAsync();
        var download = await Page.RunAndWaitForDownloadAsync(() => Viewer.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = $"Download {name}", Exact = true }).ClickAsync());
        var path = await download.PathAsync();
        return await File.ReadAllBytesAsync(path);
    }

    public async Task RenameAsync(string name, string newName)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Rename {name}", Exact = true }).ClickAsync();
        await Page.GetByLabel($"New name for {name}").FillAsync(newName);
        await Table.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Rename", Exact = true }).ClickAsync();
    }

    /// <summary>The folder picker that opens for <paramref name="name"/>.</summary>
    public ILocator FolderPicker(string name) => Page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = $"Move {name} to…", Exact = true });

    public ILocator MoveHereButton(string name) => FolderPicker(name).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Move here", Exact = true });

    public ILocator PickerFolder(string name, string folder) =>
        FolderPicker(name).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = $"Open {folder}", Exact = true });

    public async Task<ILocator> OpenFolderPickerAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Move {name}", Exact = true }).ClickAsync();
        var picker = FolderPicker(name);
        await Assertions.Expect(picker).ToBeVisibleAsync();
        return picker;
    }

    /// <summary>Opens the top of the space in the picker, then each folder of <paramref name="folder"/> in turn.</summary>
    public async Task BrowseToAsync(string name, string folder)
    {
        var picker = FolderPicker(name);
        await picker.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Button).First.ClickAsync();
        foreach (var part in folder.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            await PickerFolder(name, part).ClickAsync();
            await Assertions.Expect(picker.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Button).Last).ToHaveTextAsync(part);
        }
    }

    public async Task MoveAsync(string name, string folder)
    {
        await OpenFolderPickerAsync(name);
        await BrowseToAsync(name, folder);
        await MoveHereButton(name).ClickAsync();
        await Assertions.Expect(FolderPicker(name)).ToHaveCountAsync(0);
    }

    public ILocator SharePanel => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Sharing" });

    public ILocator UploadControl => Page.GetByLabel("Upload files");

    /// <summary>Shares a folder or a file of the list with an account found by its user name, with the right whose label is given.</summary>
    public async Task ShareAsync(string folder, string userName, string rightLabel)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Share {folder}", Exact = true }).ClickAsync();
        await SharePanel.GetByRole(AriaRole.Checkbox, new LocatorGetByRoleOptions { Name = userName, Exact = true }).CheckAsync();
        await SharePanel.GetByLabel("Right to give").SelectOptionAsync(new SelectOptionValue { Label = rightLabel });
        await SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Give access" }).ClickAsync();
        await Assertions.Expect(SharePanel.GetByRole(AriaRole.Cell, new LocatorGetByRoleOptions { Name = userName, Exact = true })).ToBeVisibleAsync();
    }

    /// <summary>Opens the public link panel of an entry of the list, which lists the links already made to it.</summary>
    public async Task<ILocator> OpenLinkPanelAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Public link to {name}", Exact = true }).ClickAsync();
        var panel = Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Public link" });
        await Assertions.Expect(panel).ToBeVisibleAsync();
        return panel;
    }

    /// <summary>Creates a public link to an entry of the list and returns the address the panel shows once.</summary>
    public async Task<string> CreateLinkAsync(string name, string? password = null, bool drop = false)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Public link to {name}", Exact = true }).ClickAsync();
        var panel = Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Public link" });
        if (drop)
        {
            await panel.GetByLabel("Only send files into it").CheckAsync();
        }

        if (password is not null)
        {
            await panel.GetByLabel("Password (optional)").FillAsync(password);
        }

        await panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Create link" }).ClickAsync();
        var link = panel.GetByLabel("Link", new LocatorGetByLabelOptions { Exact = true });
        await Assertions.Expect(link).ToHaveValueAsync(new System.Text.RegularExpressions.Regex("/s/", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)));
        return await link.InputValueAsync();
    }

    /// <summary>Opens the panel of the earlier versions of a file of the list.</summary>
    public async Task<ILocator> OpenVersionsAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Earlier versions of {name}", Exact = true }).ClickAsync();
        var panel = Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Versions" });
        await Assertions.Expect(panel).ToBeVisibleAsync();
        return panel;
    }

    /// <summary>Plays the songs of the folder from the named one, in the player bar.</summary>
    public Task PlayFolderFromAsync(string name) =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Play the folder from {name}", Exact = true }).ClickAsync();

    public Task EnqueueAsync(string name) =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Add {name} to the queue", Exact = true }).ClickAsync();

    /// <summary>The row of an entry, with its actions or what is happening to it.</summary>
    public ILocator Row(string name) =>
        Page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { Has = FolderLink(name).Or(FileLink(name)) });

    /// <summary>Deletes an entry and answers the question the screen asks first. The entry goes to the trash.</summary>
    public async Task DeleteAsync(string name)
    {
        await AskToDeleteAsync(name);
        await ConfirmAsync("Delete");
    }
}
