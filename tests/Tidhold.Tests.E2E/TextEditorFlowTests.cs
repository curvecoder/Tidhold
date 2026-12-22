using System.Text;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The text and Markdown editor of the files screen against a real server (ADR 0044).</summary>
public sealed class TextEditorFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task TextEditor_WhenAMarkdownFileIsEditedAndSaved_KeepsTheNewTextAndPreviewsIt()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("notes.md", Encoding.UTF8.GetBytes("# Shopping\n"));

        var editor = await TextEditorPanel.OpenAsync(files, "notes.md");
        await Expect(editor.Text).ToHaveValueAsync("# Shopping\n");
        await editor.ReplaceTextAsync("# Shopping\n\n- **bread**\n- <script>milk</script>\n");
        await editor.SaveAsync();
        await Expect(editor.Status).ToHaveTextAsync("Saved.");
        await editor.ShowPreviewAsync();

        await Expect(editor.Preview.GetByRole(AriaRole.Heading, new LocatorGetByRoleOptions { Name = "Shopping" })).ToBeVisibleAsync();
        await Expect(editor.Preview.Locator("strong")).ToHaveTextAsync("bread");
        await Expect(editor.Preview.Locator("script")).ToHaveCountAsync(0);
        await Expect(editor.Preview).ToContainTextAsync("<script>milk</script>");
        Assert.Equal("# Shopping\n\n- **bread**\n- <script>milk</script>\n", Encoding.UTF8.GetString(await files.DownloadAsync("notes.md")));
    }

    [Fact]
    public async Task TextEditor_WhenTheFileChangedSinceItWasOpened_RefusesTheSaveUntilTheUserKeepsTheirText()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("todo.txt", Encoding.UTF8.GetBytes("first"));
        var editor = await TextEditorPanel.OpenAsync(files, "todo.txt");

        await files.ChooseFilesAsync(new FilePayload { Name = "todo.txt", MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes("from the phone") });
        await files.Uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Replace todo.txt" }).ClickAsync();
        await Expect(files.Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "todo.txt" })).ToContainTextAsync("14 B");
        await editor.ReplaceTextAsync("from the browser");
        await editor.SaveAsync();
        await Expect(editor.Conflict).ToContainTextAsync("Someone changed this file after you opened it.");
        Assert.Equal("from the phone", Encoding.UTF8.GetString(await files.DownloadAsync("todo.txt")));
        await editor.KeepMyTextAsync();
        await Expect(editor.Conflict).ToHaveCountAsync(0);
        await editor.SaveAsync();

        await Expect(editor.Status).ToHaveTextAsync("Saved.");
        Assert.Equal("from the browser", Encoding.UTF8.GetString(await files.DownloadAsync("todo.txt")));
    }

    [Fact]
    public async Task TextEditor_WhenTheUserReloadsAfterAConflict_ShowsTheNewerVersion()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("todo.txt", Encoding.UTF8.GetBytes("first"));
        var editor = await TextEditorPanel.OpenAsync(files, "todo.txt");
        await files.ChooseFilesAsync(new FilePayload { Name = "todo.txt", MimeType = "text/plain", Buffer = Encoding.UTF8.GetBytes("from the phone") });
        await files.Uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Replace todo.txt" }).ClickAsync();
        await Expect(files.Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "todo.txt" })).ToContainTextAsync("14 B");
        await editor.ReplaceTextAsync("from the browser");
        await editor.SaveAsync();
        await Expect(editor.Conflict).ToBeVisibleAsync();

        await editor.ReloadAsync();

        await Expect(editor.Conflict).ToHaveCountAsync(0);
        await Expect(editor.Text).ToHaveValueAsync("from the phone");
    }

    [Fact]
    public async Task NewTextFile_WhenNamedWithoutExtension_CreatesAnEmptyTextFileAndOpensIt()
    {
        var files = await OpenOwnFolderAsync();

        await files.NameTextFileAsync("shopping");
        var editor = new TextEditorPanel(files.Page, "shopping.txt");
        await Expect(editor.Text).ToHaveValueAsync(string.Empty);
        await editor.ReplaceTextAsync("milk");
        await editor.SaveAsync();

        await Expect(editor.Status).ToHaveTextAsync("Saved.");
        await Expect(files.FileLink("shopping.txt")).ToBeVisibleAsync();
        Assert.Equal("milk", Encoding.UTF8.GetString(await files.DownloadAsync("shopping.txt")));
    }

    [Fact]
    public async Task NewTextFile_WhenAFileHasTheName_RefusesItAndLeavesTheFileUntouched()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("notes.md", Encoding.UTF8.GetBytes("keep me"));

        await files.NameTextFileAsync("notes.md");

        await Expect(files.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("notes.md already exists in this folder.");
        await Expect(new TextEditorPanel(files.Page, "notes.md").Panel).ToHaveCountAsync(0);
        Assert.Equal("keep me", Encoding.UTF8.GetString(await files.DownloadAsync("notes.md")));
    }

    [Fact]
    public async Task TextEditor_WhenClosedWithUnsavedChanges_AsksBeforeLosingThem()
    {
        var files = await OpenOwnFolderAsync();
        await files.UploadAsync("todo.txt", Encoding.UTF8.GetBytes("first"));
        var editor = await TextEditorPanel.OpenAsync(files, "todo.txt");
        await editor.ReplaceTextAsync("changed");

        await editor.CloseAsync();
        await Expect(editor.Confirmation).ToContainTextAsync("Close without saving your changes?");
        await editor.AnswerConfirmationAsync("Cancel");
        await Expect(editor.Confirmation).ToHaveCountAsync(0);
        await Expect(editor.Text).ToHaveValueAsync("changed");
        await editor.CloseAsync();
        await editor.ConfirmAsync("Close without saving");

        await Expect(editor.Panel).ToHaveCountAsync(0);
        Assert.Equal("first", Encoding.UTF8.GetString(await files.DownloadAsync("todo.txt")));
    }

    private async Task<FilesPage> OpenOwnFolderAsync()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var name = $"edit-{Guid.NewGuid():N}";
        var home = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await home.ClearFinishedUploadsAsync();
        await home.CreateFolderAsync(name);
        await home.OpenFolderAsync(name);
        return home;
    }
}
