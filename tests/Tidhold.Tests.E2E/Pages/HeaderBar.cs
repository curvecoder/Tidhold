using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The top bar: the search field, the account menu opened from the avatar and, on a phone, the menu button.</summary>
public sealed class HeaderBar(IPage page) : BasePage(page)
{
    public ILocator Banner => Page.GetByRole(AriaRole.Banner);

    /// <summary>The avatar button, named after the person signed in, that opens the account menu.</summary>
    public ILocator AccountButton => Banner.Locator("button[aria-haspopup=menu]");

    public ILocator AccountMenu => Page.GetByRole(AriaRole.Menu);

    /// <summary>The button that opens the side bar as a drawer on a phone.</summary>
    public ILocator DrawerButton => Banner.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Open the menu", Exact = true });

    /// <summary>Types the text in the search field of the top bar and sends it.</summary>
    public async Task SearchAsync(string text)
    {
        var field = Page.GetByRole(AriaRole.Searchbox, new PageGetByRoleOptions { Name = "Search your files and shared folders" });
        await field.FillAsync(text);
        await field.PressAsync("Enter");
    }

    public async Task<ILocator> OpenAccountMenuAsync()
    {
        await AccountButton.ClickAsync();
        await Assertions.Expect(AccountMenu).ToBeVisibleAsync();
        return AccountMenu;
    }

    public ILocator MenuItem(string name) => AccountMenu.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = name, Exact = true });

    public async Task SignOutAsync()
    {
        await OpenAccountMenuAsync();
        await MenuItem("Sign out").ClickAsync();
    }
}
