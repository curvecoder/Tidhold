using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class AdministrationPage(IPage page) : BasePage(page)
{
    public ILocator Users => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Users", Exact = true });

    public ILocator Checks => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Checks", Exact = true });

    public ILocator DeletedAccounts => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Deleted accounts", Exact = true });

    /// <summary>The row of <paramref name="userName"/> in the users table.</summary>
    /// <summary>Row of a setting in the Settings tab, found by its full key.</summary>
    public ILocator Setting(string key) => Page.Locator($"tr[data-key='{key}']");

    public async Task ChangeSettingAsync(string key, string value)
    {
        var row = Setting(key);
        await row.GetByLabel(key, new LocatorGetByLabelOptions { Exact = true }).FillAsync(value);
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save" }).ClickAsync();
    }

    public ILocator User(string userName) => Users.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = userName });

    public Task ClickInRowAsync(ILocator row, string button) =>
        row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = button, Exact = true }).ClickAsync();

    public static async Task<AdministrationPage> OpenAsync(IPage page, Uri baseAddress, string tab)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/admin").ToString());
        await page.GetByRole(AriaRole.Tab, new PageGetByRoleOptions { Name = tab }).ClickAsync();
        return new AdministrationPage(page);
    }

    /// <summary>Creates a user and returns the invitation link the screen shows.</summary>
    public async Task<string> InviteAsync(string userName, string displayName)
    {
        await Page.GetByLabel("User name").FillAsync(userName);
        await Page.GetByLabel("Display name").FillAsync(displayName);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create and get an invitation link" }).ClickAsync();
        var link = Page.GetByLabel($"Invitation link for {userName}");
        await Assertions.Expect(link).ToBeVisibleAsync();
        return await link.InputValueAsync();
    }

    public async Task CreateGroupAsync(string name)
    {
        await Page.GetByLabel("Group name").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create the group" }).ClickAsync();
    }

    public ILocator Group(string name) => Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = $"Group {name}" });

    public async Task AddMemberAsync(string group, string option)
    {
        await Group(group).GetByLabel("Add a member").SelectOptionAsync(new SelectOptionValue { Label = option });
        await Group(group).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add", Exact = true }).ClickAsync();
    }

    public async Task AddLocationAsync(string name, string folder)
    {
        await Page.GetByLabel("Location name").FillAsync(name);
        await Page.GetByLabel("Folder on the server").FillAsync(folder);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Add the location" }).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Cell, new PageGetByRoleOptions { Name = folder })).ToBeVisibleAsync();
    }

    public async Task MoveFilesAsync(string userName, string location)
    {
        await Page.GetByRole(AriaRole.Combobox, new PageGetByRoleOptions { Name = "User" }).SelectOptionAsync(new SelectOptionValue { Label = $"{userName} ({userName})" });
        await Page.GetByLabel("Move to").SelectOptionAsync(new SelectOptionValue { Label = location });
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Move the files" }).ClickAsync();
    }

    /// <summary>The row of the latest move of <paramref name="userName"/> in the moves table.</summary>
    public ILocator Move(string userName) =>
        Page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { Has = Page.GetByRole(AriaRole.Cell, new PageGetByRoleOptions { Name = userName, Exact = true }) });

    public async Task BlockAsync(string network, string reason)
    {
        await Page.GetByLabel("Network or address").FillAsync(network);
        await Page.GetByLabel("Reason").FillAsync(reason);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Block", Exact = true }).ClickAsync();
    }
}
