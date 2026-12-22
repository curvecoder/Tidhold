using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The text editor of the files screen, opened on one file (ADR 0044).</summary>
public sealed class TextEditorPanel(IPage page, string name) : BasePage(page)
{
    public ILocator Panel => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Text editor" });

    public ILocator Text => Panel.GetByLabel($"Text of {name}");

    public ILocator Preview => Panel.GetByTestId("markdown-preview");

    public ILocator Conflict => Panel.GetByRole(AriaRole.Alert);

    public ILocator Status => Panel.GetByRole(AriaRole.Status);

    /// <summary>Opens the editor on a file of the list.</summary>
    public static async Task<TextEditorPanel> OpenAsync(FilesPage files, string name)
    {
        await files.Table.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = $"Edit {name}", Exact = true }).ClickAsync();
        var editor = new TextEditorPanel(files.Page, name);
        await Assertions.Expect(editor.Text).ToBeVisibleAsync();
        return editor;
    }

    public Task ReplaceTextAsync(string text) => Text.FillAsync(text);

    public Task SaveAsync() => Button("Save").ClickAsync();

    public Task ShowPreviewAsync() => Button("Preview").ClickAsync();

    public Task KeepMyTextAsync() => Button("Keep my text").ClickAsync();

    public Task ReloadAsync() => Button("Reload the file").ClickAsync();

    /// <summary>Clicks Close. With unsaved changes, the app asks first whether to lose them.</summary>
    public Task CloseAsync() => Button("Close").ClickAsync();

    private ILocator Button(string label) => Panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = label, Exact = true });
}
