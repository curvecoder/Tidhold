using System.IO.Compression;
using AwesomeAssertions;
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
        await Expect(files.Uploads).ToContainTextAsync("1 of 1 files sent");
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
    public async Task Move_WhenTheFolderIsMovedWithThePicker_RefusesItselfAndAcceptsAFolderMadeThere()
    {
        var files = await OpenOwnFolderAsync();
        await files.CreateFolderAsync("Albums");
        await files.OpenFolderAsync("Albums");
        await files.CreateFolderAsync("Inside");
        await files.FolderPath.GetByRole(AriaRole.Link).Nth(-2).ClickAsync();

        var picker = await files.OpenFolderPickerAsync("Albums");
        await Expect(files.MoveHereButton("Albums")).ToBeDisabledAsync();
        await Expect(files.PickerFolder("Albums", "Albums")).ToBeDisabledAsync();
        await picker.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "New folder", Exact = true }).ClickAsync();
        await picker.GetByLabel("Folder name").FillAsync("Shelf");
        await picker.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Create folder", Exact = true }).ClickAsync();
        await files.PickerFolder("Albums", "Shelf").ClickAsync();
        await files.MoveHereButton("Albums").ClickAsync();

        await Expect(picker).ToHaveCountAsync(0);
        await Expect(files.FileLink("Albums")).ToHaveCountAsync(0);
        await files.OpenFolderAsync("Shelf");
        await Expect(files.FileLink("Albums")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Move_WhenThePickerIsClosedWithEscape_LeavesTheFileAndGivesTheFocusBack()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("stay.txt", [1]);

        await files.OpenFolderPickerAsync("stay.txt");
        await files.Page.Keyboard.PressAsync("Escape");

        await Expect(files.FolderPicker("stay.txt")).ToHaveCountAsync(0);
        await Expect(files.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Move stay.txt", Exact = true })).ToBeFocusedAsync();
        await Expect(files.FileLink("stay.txt")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Delete_WhileTheFolderIsBeingDeleted_ShowsItAndTakesItsActionsAway()
    {
        var files = await OpenOwnFolderAsync();
        await files.CreateFolderAsync("Large");
        await files.CreateFolderAsync("Other");
        await using var requests = await HeldRequests.OfDeletesAsync(files.Page, "**/api/files?path=*");

        await files.DeleteAsync("Large");

        await Expect(files.Row("Large")).ToContainTextAsync("Deleting…");
        await Expect(files.Row("Large").GetByRole(AriaRole.Button)).ToHaveCountAsync(0);
        await Expect(files.Row("Other").GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete Other", Exact = true })).ToBeEnabledAsync();
        await Expect(files.Announcement).ToBeFocusedAsync();
        await files.CreateFolderAsync("Made meanwhile");
        await Expect(files.FolderLink("Made meanwhile")).ToBeVisibleAsync();
        requests.Release();
        await Expect(files.FolderLink("Large")).ToHaveCountAsync(0);
        requests.Count.Should().Be(1);
    }

    [Fact]
    public async Task Delete_WhenCancelledInTheDialog_KeepsTheFileAndGivesTheFocusBack()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("keep.txt", [1]);
        var deleteButton = files.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Delete keep.txt", Exact = true });

        await files.AskToDeleteAsync("keep.txt");
        await Expect(files.Confirmation).ToContainTextAsync("It goes to your trash, where it can be restored.");
        await Expect(files.Confirmation.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel", Exact = true })).ToBeFocusedAsync();
        await files.Page.Keyboard.PressAsync("Escape");

        await Expect(files.Confirmation).ToHaveCountAsync(0);
        await Expect(deleteButton).ToBeFocusedAsync();
        await Expect(files.FileLink("keep.txt")).ToBeVisibleAsync();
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

    [Fact]
    public async Task Versions_WhenAReplacedFileIsRestored_BringsBackTheEarlierContent()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("notes.txt", [1]);
        await files.ChooseFilesAsync(new FilePayload { Name = "notes.txt", MimeType = "text/plain", Buffer = [2, 2] });
        await files.Uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Replace notes.txt" }).ClickAsync();
        await Expect(files.Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "notes.txt" })).ToContainTextAsync("2 B");

        var panel = await files.OpenVersionsAsync("notes.txt");
        await Expect(panel.GetByTestId("versions").GetByRole(AriaRole.Listitem)).ToHaveCountAsync(1);
        await panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Restore" }).ClickAsync();
        await files.ConfirmAsync("Restore");
        await Expect(files.Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "notes.txt" })).ToContainTextAsync("1 B");

        Assert.Equal([1], await files.DownloadAsync("notes.txt"));
        await Expect(panel.GetByTestId("versions").GetByRole(AriaRole.Listitem)).ToHaveCountAsync(1);
    }

    [Fact]
    public async Task UploadFolder_WhenAFolderIsChosen_CreatesItsSubfoldersAndSendsItsFiles()
    {
        var files = await OpenOwnFolderAsync();
        using var source = new LocalFolder();
        source.Write("Holidays/notes.txt", [1, 2]);
        source.Write("Holidays/2026/beach.jpg", [3, 3, 3]);

        await files.ChooseFolderAsync(Path.Combine(source.Path, "Holidays"));

        await Expect(files.Uploads).ToContainTextAsync("2 of 2 files sent");
        await files.OpenFolderAsync("Holidays");
        await Expect(files.FileLink("notes.txt")).ToBeVisibleAsync();
        await files.OpenFolderAsync("2026");
        Assert.Equal([3, 3, 3], await files.DownloadFromViewerAsync("beach.jpg"));
    }

    [Theory]
    [InlineData(1280, 800)]
    [InlineData(390, 844)]
    public async Task Viewer_WhenThePhotoIsLargerThanTheScreen_FitsItInTheWindow(int width, int height)
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("panorama.jpg", Documentation.FamilySeeder.Photo(seed: 7, width: 4000, height: 3000));
        await files.ShowGalleryAsync();
        // The tests of this class share one page: its size goes back to what it was for the next test.
        var size = files.Page.ViewportSize ?? throw new InvalidOperationException("The shared page has no viewport size.");
        await files.Page.SetViewportSizeAsync(width, height);
        try
        {
            await files.Gallery.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "panorama.jpg" }).ClickAsync();
            var photo = files.Viewer.Locator("img");
            await Expect(photo).ToHaveJSPropertyAsync("complete", true);

            var box = await photo.BoundingBoxAsync() ?? throw new InvalidOperationException("The photo of the viewer has no position on the screen.");
            box.X.Should().BeGreaterThanOrEqualTo(0);
            box.Y.Should().BeGreaterThanOrEqualTo(0);
            (box.X + box.Width).Should().BeLessThanOrEqualTo(width);
            (box.Y + box.Height).Should().BeLessThanOrEqualTo(height);
            ((double)box.Width / box.Height).Should().BeApproximately(4000.0 / 3000.0, 0.02);
            await files.Viewer.PressAsync("Escape");
        }
        finally
        {
            await files.Page.SetViewportSizeAsync(size.Width, size.Height);
        }

        await files.ShowListAsync();
    }

    [Fact]
    public async Task Gallery_WhenAPhotoIsOpened_ShowsItInTheViewerAndMovesToTheNextOne()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("a.jpg", [1]);
        await files.UploadAsync("b.mp4", [2]);
        await files.UploadAsync("c.mp3", [3]);
        await files.UploadAsync("notes.txt", [4]);

        await files.ShowGalleryAsync();
        await files.Gallery.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "a.jpg" }).ClickAsync();

        // Music plays in the player bar, so the viewer moves through the photo and the video only.
        await Expect(files.Viewer).ToHaveAccessibleNameAsync("Viewer: a.jpg");
        await Expect(files.Viewer).ToContainTextAsync("1 of 2");
        await files.Viewer.PressAsync("ArrowRight");
        await Expect(files.Viewer).ToHaveAccessibleNameAsync("Viewer: b.mp4");
        await Expect(files.Viewer.Locator("video")).ToHaveCountAsync(1);
        await files.Viewer.PressAsync("Escape");
        await Expect(files.Viewer).ToHaveCountAsync(0);
        await files.Page.ReloadAsync();
        await Expect(files.Gallery).ToBeVisibleAsync();
        await files.ShowListAsync();
    }

    [Fact]
    public async Task Viewer_WhenTheBackButtonIsPressed_ClosesThePhotoAndStaysInTheFolder()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("a.jpg", [1]);

        await files.ShowGalleryAsync();
        await files.Gallery.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "a.jpg" }).ClickAsync();
        await Expect(files.Viewer).ToBeVisibleAsync();
        var address = files.Page.Url;

        await files.Page.GoBackAsync();

        await Expect(files.Viewer).ToHaveCountAsync(0);
        files.Page.Url.Should().Be(address);
        await files.ShowListAsync();
    }

    [Fact]
    public async Task UploadFolder_WhenItsFilesExistAlready_ReplacesThemAllAtOnce()
    {
        var files = await OpenOwnFolderAsync();
        using var source = new LocalFolder();
        source.Write("Album/a.txt", [1]);
        source.Write("Album/b.txt", [1]);
        await files.ChooseFolderAsync(Path.Combine(source.Path, "Album"));
        await Expect(files.Uploads).ToContainTextAsync("2 of 2 files sent");
        source.Write("Album/a.txt", [2, 2]);
        source.Write("Album/b.txt", [2, 2]);

        await files.ChooseFolderAsync(Path.Combine(source.Path, "Album"));
        await files.Uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Replace all" }).ClickAsync();

        await Expect(files.Uploads).ToContainTextAsync("4 of 4 files sent");
        await Expect(files.Uploads.GetByText("Name taken")).ToHaveCountAsync(0);
        await files.OpenFolderAsync("Album");
        Assert.Equal([2, 2], await files.DownloadAsync("b.txt"));
    }

    [Fact]
    public async Task UploadFolder_WhenTheUserOpensAnotherPage_KeepsShowingTheUploads()
    {
        var files = await OpenOwnFolderAsync();
        using var source = new LocalFolder();
        source.Write("Trip/a.txt", [1]);
        await files.ChooseFolderAsync(Path.Combine(source.Path, "Trip"));
        await Expect(files.Uploads).ToContainTextAsync("1 of 1 files sent");

        await new SideBar(files.Page).OpenAsync("Shared");

        await Expect(files.Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Uploads" })).ToContainTextAsync("1 of 1 files sent");
    }

    [Fact]
    public async Task DownloadFolder_WhenTheButtonIsClicked_ReturnsAZipOfTheFolder()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("notes.txt", [1, 2, 3]);

        var download = await files.Page.RunAndWaitForDownloadAsync(
            () => files.Page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Download this folder" }).ClickAsync());

        download.SuggestedFilename.Should().EndWith(".zip");
        using var archive = new ZipArchive(File.OpenRead(await download.PathAsync()), ZipArchiveMode.Read);
        archive.Entries.Select(entry => entry.FullName).Should().Equal("notes.txt");
    }

    private async Task<FilesPage> OpenOwnFolderAsync()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var name = $"test-{Guid.NewGuid():N}";
        var home = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await home.ClearFinishedUploadsAsync();
        await home.CreateFolderAsync(name);
        await home.OpenFolderAsync(name);
        return home;
    }

    private static Task<string> CurrentFolderAsync(FilesPage files) =>
        files.FolderPath.Locator("[aria-current='page']").InnerTextAsync();
}
