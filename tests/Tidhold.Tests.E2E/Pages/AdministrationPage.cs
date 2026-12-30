using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class AdministrationPage(IPage page) : BasePage(page)
{
    public ILocator Users => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Users", Exact = true });

    public ILocator Checks => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Checks", Exact = true });

    public ILocator DeletedAccounts => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Deleted accounts", Exact = true });

    /// <summary>Row of a setting in the Settings tab, found by its full key.</summary>
    public ILocator Setting(string key) => Page.Locator($"tr[data-key='{key}']");

    public async Task ChangeSettingAsync(string key, string value)
    {
        var row = Setting(key);
        await row.GetByLabel(key, new LocatorGetByLabelOptions { Exact = true }).FillAsync(value);
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save" }).ClickAsync();
    }

    /// <summary>The dialog that asks for the password again before a sensitive setting changes (ADR 0037).</summary>
    public ILocator Reauthentication => Page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = "Confirm it is you" });

    /// <summary>Answers the confirmation dialog with the password and the passkey of the virtual authenticator.</summary>
    public async Task ConfirmWithPasskeyAsync(string password)
    {
        await Assertions.Expect(Reauthentication).ToBeVisibleAsync();
        await Reauthentication.GetByLabel("Password", new LocatorGetByLabelOptions { Exact = true }).FillAsync(password);
        await Reauthentication.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirm", Exact = true }).ClickAsync();
        await Assertions.Expect(Reauthentication).ToBeHiddenAsync();
    }

    /// <summary>The row of <paramref name="userName"/> in the users table.</summary>
    public ILocator User(string userName) => Users.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = userName });

    /// <summary>The details panel of the account that is open.</summary>
    public ILocator UserPanel => Page.GetByRole(AriaRole.Dialog);

    /// <summary>Opens the details panel of <paramref name="userName"/> from its row.</summary>
    public async Task OpenUserAsync(string userName)
    {
        await User(userName).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = $"Open {userName}", Exact = true }).ClickAsync();
        await Assertions.Expect(UserPanel).ToBeVisibleAsync();
    }

    public async Task CloseUserAsync()
    {
        await UserPanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close the panel", Exact = true }).ClickAsync();
        await Assertions.Expect(UserPanel).ToHaveCountAsync(0);
    }

    /// <summary>Clicks an action of the open panel. The actions that change an account then ask for a confirmation.</summary>
    public Task ClickInPanelAsync(string button) =>
        UserPanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = button, Exact = true }).ClickAsync();

    /// <summary>
    /// Opens the panel of <paramref name="userName"/>, deletes the account and confirms, with the password when the session did
    /// not give it in the last minutes.
    /// </summary>
    public async Task DeleteUserAsync(string userName, string password)
    {
        await OpenUserAsync(userName);
        await ClickInPanelAsync("Delete the account");
        await AnswerConfirmationAsync("Delete the account");
        await Assertions.Expect(Reauthentication.Or(DeletedAccount(userName)).First).ToBeVisibleAsync();
        if (await Reauthentication.IsVisibleAsync())
        {
            await ConfirmWithPasskeyAsync(password);
        }

        await Assertions.Expect(UserPanel).ToHaveCountAsync(0);
    }

    /// <summary>Creates a service account from the form above the users table and waits for its row (ADR 0041).</summary>
    public async Task CreateServiceAccountAsync(string name)
    {
        await Page.GetByLabel("Service name").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Create the service account", Exact = true }).ClickAsync();
        await Assertions.Expect(User(name)).ToBeVisibleAsync();
    }

    /// <summary>The line of the open panel that counts the API tokens of the account.</summary>
    public ILocator ApiTokenCount => UserPanel.GetByTestId("api-token-count");

    public ILocator NewApiToken => UserPanel.GetByTestId("new-api-token");

    /// <summary>Gives the service account of the open panel a token with one right and returns it as shown, the one time it is.</summary>
    public async Task<string> CreateServiceTokenAsync(string name, string scope)
    {
        await UserPanel.GetByLabel("Name", new LocatorGetByLabelOptions { Exact = true }).FillAsync(name);
        await UserPanel.GetByLabel(scope).CheckAsync();
        await UserPanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Create an API token", Exact = true }).ClickAsync();
        await Assertions.Expect(NewApiToken).ToBeVisibleAsync();
        return await NewApiToken.InnerTextAsync();
    }

    /// <summary>Types the limits in the form of the open panel and saves them. An empty value follows the default.</summary>
    public async Task SetLimitsAsync(string storage, string unit, string requests)
    {
        await UserPanel.GetByLabel("Storage limit", new LocatorGetByLabelOptions { Exact = true }).FillAsync(storage);
        await UserPanel.GetByLabel("Unit", new LocatorGetByLabelOptions { Exact = true }).SelectOptionAsync(unit);
        await UserPanel.GetByLabel("Request limit", new LocatorGetByLabelOptions { Exact = true }).FillAsync(requests);
        await UserPanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save the limits", Exact = true }).ClickAsync();
    }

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

    /// <summary>Clicks Delete in the card of the group. The screen then asks for a confirmation.</summary>
    public Task AskToDeleteGroupAsync(string name) =>
        Group(name).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete", Exact = true }).ClickAsync();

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
        await ConfirmAsync("Move the files");
    }

    /// <summary>The row of the latest move of <paramref name="userName"/> in the moves table.</summary>
    public ILocator Move(string userName) =>
        Page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { Has = Page.GetByRole(AriaRole.Cell, new PageGetByRoleOptions { Name = userName, Exact = true }) });

    /// <summary>The row of <paramref name="userName"/> in the table of deleted accounts.</summary>
    public ILocator DeletedAccount(string userName) => DeletedAccounts.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = userName });

    /// <summary>The row of <paramref name="network"/> in the table of blocked networks.</summary>
    public ILocator BlockedNetwork(string network) =>
        Page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { Has = Page.GetByRole(AriaRole.Cell, new PageGetByRoleOptions { Name = network, Exact = true }) });

    public async Task BlockAsync(string network, string reason)
    {
        await Page.GetByLabel("Network or address").FillAsync(network);
        await Page.GetByLabel("Reason").FillAsync(reason);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Block", Exact = true }).ClickAsync();
    }

    /// <summary>One of the two lists of the Allowed networks tab: administration or signed-in-area.</summary>
    public ILocator AllowedNetworkList(string list) => Page.Locator($"section[data-list='{list}']");

    /// <summary>The row of <paramref name="network"/> in an allowed networks list.</summary>
    public ILocator AllowedNetwork(string list, string network) =>
        AllowedNetworkList(list).GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { Has = Page.GetByText(network, new PageGetByTextOptions { Exact = true }) });

    public async Task AllowNetworkAsync(string list, string network)
    {
        var section = AllowedNetworkList(list);
        await section.GetByLabel("Network or address").FillAsync(network);
        await section.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add", Exact = true }).ClickAsync();
    }

    public Task AllowMyAddressAsync(string list) =>
        AllowedNetworkList(list).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add my address", Exact = true }).ClickAsync();

    public Task RemoveAllowedNetworkAsync(string list, string network) =>
        AllowedNetwork(list, network).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove", Exact = true }).ClickAsync();
}
