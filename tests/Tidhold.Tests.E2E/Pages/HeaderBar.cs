using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class HeaderBar(IPage page) : BasePage(page)
{
    /// <summary>Types the text in the search field of the top bar and sends it.</summary>
    public async Task SearchAsync(string text)
    {
        var field = Page.GetByRole(AriaRole.Searchbox, new PageGetByRoleOptions { Name = "Search your files and shared folders" });
        await field.FillAsync(text);
        await field.PressAsync("Enter");
    }

    public Task SignOutAsync() => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Sign out", Exact = true }).ClickAsync();
}
