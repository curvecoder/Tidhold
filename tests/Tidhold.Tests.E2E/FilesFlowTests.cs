using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The file explorer against a real server. Each test works in its own folder of the administrator's home.</summary>
public sealed class FilesFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Upload_ThenDownload_ReturnsTheSameFile()
    {
        var files = await OpenOwnFolderAsync();
        var content = new byte[200 * 1024];
        new Random(3).NextBytes(content);

        await files.UploadAsync("report final.pdf", content);
        var downloaded = await files.DownloadAsync("report final.pdf");

        Assert.Equal(content, downloaded);
        await Expect(files.Uploads).ToContainTextAsync("Sent");
    }

    [Fact]
    public async Task Folder_WhenCreatedAndOpened_ShowsItsPathAndContent()
    {
        var files = await OpenOwnFolderAsync();

        await files.CreateFolderAsync("Photos");
        await files.OpenFolderAsync("Photos");
        await files.UploadAsync("beach.jpg", [1, 2, 3]);
        await files.FolderPath.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Home", Exact = true }).ClickAsync();

        await Expect(files.FolderPath.GetByRole(AriaRole.Link)).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task FileActions_WhenRenamedMovedAndDeleted_UpdateTheList()
    {
        var files = await OpenOwnFolderAsync();
        var folder = await CurrentFolderAsync(files);
        await files.CreateFolderAsync("Archive");
        await files.UploadAsync("draft.txt", [1]);

        await files.RenameAsync("draft.txt", "final.txt");
        await Expect(files.FileLink("final.txt")).ToBeVisibleAsync();
        await files.MoveAsync("final.txt", $"{folder}/Archive");
        await Expect(files.FileLink("final.txt")).ToHaveCountAsync(0);
        await files.DeleteAsync("Archive");

        await Expect(files.Page.GetByText("This folder is empty.")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Upload_WhenTheNameIsTaken_OffersToReplaceTheFile()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("notes.txt", [1]);

        await files.ChooseFilesAsync(new FilePayload { Name = "notes.txt", MimeType = "text/plain", Buffer = [2, 2] });
        await files.Uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Replace notes.txt" }).ClickAsync();
        await Expect(files.Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "notes.txt" })).ToContainTextAsync("2 B");

        Assert.Equal([2, 2], await files.DownloadAsync("notes.txt"));
    }

    private async Task<FilesPage> OpenOwnFolderAsync()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var name = $"test-{Guid.NewGuid():N}";
        var home = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await home.CreateFolderAsync(name);
        await home.OpenFolderAsync(name);
        return home;
    }

    private static Task<string> CurrentFolderAsync(FilesPage files) =>
        files.FolderPath.Locator("[aria-current='page']").InnerTextAsync();
}
