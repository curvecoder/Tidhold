using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>The side bar, the account menu, the New menu of the files and the drawer that holds the side bar on a phone (T41).</summary>
public sealed class NavigationFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task SideBar_WhenAnItemIsChosen_OpensItsScreenAndMarksTheItem()
    {
        var (context, page) = await fixture.SignInNewUserAsync($"side{Guid.NewGuid():N}"[..12]);
        await using var _ = context;
        var side = new SideBar(page);

        await Expect(side.Item("My files")).ToHaveAttributeAsync("aria-current", "page");
        await Expect(side.Item("Administration")).ToHaveCountAsync(0);
        await Expect(side.StorageGauge).ToContainTextAsync("used");

        await side.OpenAsync("Shared");
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Shared", Exact = true })).ToBeVisibleAsync();
        await Expect(side.Item("Shared")).ToHaveAttributeAsync("aria-current", "page");
        await Expect(side.Item("My files")).Not.ToHaveAttributeAsync("aria-current", "page");

        await side.OpenAsync("Trash");
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Trash", Exact = true })).ToBeVisibleAsync();

        await side.OpenAsync("Calendars and contacts");
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Calendars and contacts", Level = 2 })).ToBeVisibleAsync();
        await Expect(page.GetByTestId("calendars")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task SideBar_WhenTheUserIsAnAdministrator_ShowsTheServerGroup()
    {
        var page = await fixture.GetAdministratorPageAsync();
        await FilesPage.OpenAsync(page, fixture.BaseAddress);

        await Expect(new SideBar(page).Item("Administration")).ToBeVisibleAsync();
        var header = new HeaderBar(page);
        await header.OpenAccountMenuAsync();
        await Expect(header.MenuItem("Administration")).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("Escape");
        await Expect(header.AccountMenu).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task AccountMenu_WhenUsedWithTheKeyboard_MovesWithTheArrowsAndGivesTheFocusBackOnEscape()
    {
        var (context, page) = await fixture.SignInNewUserAsync($"menu{Guid.NewGuid():N}"[..12]);
        await using var _ = context;
        var header = new HeaderBar(page);
        await Expect(header.AccountButton).ToHaveAttributeAsync("aria-haspopup", "menu");
        await Expect(header.AccountButton).ToHaveAttributeAsync("aria-expanded", "false");

        await header.AccountButton.FocusAsync();
        await page.Keyboard.PressAsync("Enter");
        await Expect(header.AccountButton).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(header.MenuItem("My account")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("End");
        await Expect(header.MenuItem("Sign out")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        await Expect(header.MenuItem("My account")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("ArrowUp");
        await Expect(header.MenuItem("Sign out")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");

        await Expect(header.AccountMenu).ToHaveCountAsync(0);
        await Expect(header.AccountButton).ToBeFocusedAsync();
        await Expect(header.AccountButton).ToHaveAttributeAsync("aria-expanded", "false");
    }

    [Fact]
    public async Task AccountMenu_WhenAnItemIsChosenOrTheUserClicksElsewhere_Closes()
    {
        var (context, page) = await fixture.SignInNewUserAsync($"acct{Guid.NewGuid():N}"[..12]);
        await using var _ = context;
        var header = new HeaderBar(page);

        await header.OpenAccountMenuAsync();
        await page.GetByRole(AriaRole.Main).ClickAsync(new LocatorClickOptions { Position = new Position { X = 4, Y = 4 } });
        await Expect(header.AccountMenu).ToHaveCountAsync(0);

        await header.OpenAccountMenuAsync();
        await header.MenuItem("My account").ClickAsync();
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Your account" })).ToBeVisibleAsync();
        await Expect(header.AccountMenu).ToHaveCountAsync(0);

        await header.SignOutAsync();
        await Expect(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Sign in", Exact = true })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task NewMenu_WhenUploadFilesIsChosen_OpensTheFilePickerAndSendsTheFiles()
    {
        var (context, page) = await fixture.SignInNewUserAsync($"newm{Guid.NewGuid():N}"[..12]);
        await using var _ = context;
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);

        await files.NewButton.FocusAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        await Expect(files.NewMenuItem("New folder")).ToBeFocusedAsync();
        await Expect(files.NewMenu.GetByRole(AriaRole.Menuitem)).ToHaveTextAsync(["New folder", "New text file", "Upload files", "Upload a folder"]);
        await page.Keyboard.PressAsync("ArrowDown");
        await Expect(files.NewMenuItem("New text file")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        await Expect(files.NewMenuItem("Upload files")).ToBeFocusedAsync();

        var chooser = await page.RunAndWaitForFileChooserAsync(() => page.Keyboard.PressAsync("Enter"));
        await chooser.SetFilesAsync(new FilePayload { Name = "picked.txt", MimeType = "text/plain", Buffer = [1, 2, 3] });

        await Expect(files.FileLink("picked.txt")).ToBeVisibleAsync();
        await Expect(files.NewMenu).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task NewMenu_WhenNewFolderIsChosenThenEscapeIsPressed_ClosesTheNameField()
    {
        var (context, page) = await fixture.SignInNewUserAsync($"fold{Guid.NewGuid():N}"[..12]);
        await using var _ = context;
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);

        await files.OpenNewMenuAsync();
        await files.NewMenuItem("New folder").ClickAsync();
        var field = page.GetByLabel("Folder name");
        await Expect(field).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");

        await Expect(field).ToHaveCountAsync(0);
        await files.CreateFolderAsync("Made from the menu");
    }

    [Fact]
    public async Task Drawer_OnAPhone_OpensFromTheMenuButtonKeepsTheFocusAndClosesOnNavigation()
    {
        var (context, page) = await fixture.SignInNewUserAsync($"draw{Guid.NewGuid():N}"[..12]);
        await using var _ = context;
        await page.SetViewportSizeAsync(390, 844);
        var header = new HeaderBar(page);
        var side = new SideBar(page);
        var drawer = page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = "Menu", Exact = true });
        await Expect(side.Navigation).ToBeHiddenAsync();

        await header.DrawerButton.ClickAsync();
        await Expect(drawer).ToBeVisibleAsync();
        await Expect(header.DrawerButton).ToHaveAttributeAsync("aria-expanded", "true");
        var close = drawer.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close the menu", Exact = true });
        await Expect(close).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Shift+Tab");
        await Expect(side.Item("Calendars and contacts")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Tab");
        await Expect(close).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Escape");
        await Expect(drawer).ToHaveCountAsync(0);
        await Expect(header.DrawerButton).ToBeFocusedAsync();

        await header.DrawerButton.ClickAsync();
        await side.OpenAsync("Trash");
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Trash", Exact = true })).ToBeVisibleAsync();
        await Expect(drawer).ToHaveCountAsync(0);
        await Expect(side.Navigation).ToBeHiddenAsync();
    }
}
