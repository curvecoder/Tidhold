using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class AdministrationPage(IPage page) : BasePage(page)
{
    public ILocator Users => Page.GetByRole(AriaRole.Table);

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

    public async Task BlockAsync(string network, string reason)
    {
        await Page.GetByLabel("Network or address").FillAsync(network);
        await Page.GetByLabel("Reason").FillAsync(reason);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Block", Exact = true }).ClickAsync();
    }
}
