using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The viewer that shows the pages of a document inside Tidhold.</summary>
public sealed class DocumentViewerPanel(IPage page, string name)
{
    public ILocator Panel => page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = $"Document: {name}", Exact = true });

    public ILocator PageCount => Panel.GetByTestId("page-count");

    public ILocator Error => Panel.GetByRole(AriaRole.Alert);

    public ILocator Download => Panel.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = $"Download {name}", Exact = true });

    /// <summary>The white sheet of a page, drawn or not.</summary>
    public ILocator Sheet(int number) => Panel.GetByRole(AriaRole.Img, new LocatorGetByRoleOptions { Name = $"Page {number}", Exact = true });

    /// <summary>The page once drawn. Until then it is only a white sheet of the right size.</summary>
    public ILocator DrawnPage(int number) => Panel.Locator($"canvas[data-page='{number}'][data-drawn='true']");

    public Task<bool> HasInkAsync(int number) => DrawnPage(number).EvaluateAsync<bool>(
        "canvas => canvas.getContext('2d').getImageData(0, 0, canvas.width, canvas.height).data.some((value, index) => index % 4 === 0 && value < 128)");

    public Task ZoomInAsync() => Button("Zoom in").ClickAsync();

    public Task TryAgainAsync() => Button("Try again").ClickAsync();

    public Task CloseAsync() => Button("Close the viewer").ClickAsync();

    private ILocator Button(string label) => Panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = label, Exact = true });
}
