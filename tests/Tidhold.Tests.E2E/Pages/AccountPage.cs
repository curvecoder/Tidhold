using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class AccountPage(IPage page) : BasePage(page)
{
    public ILocator AuthenticatorKey => Page.GetByTestId("authenticator-key");

    public ILocator RecoveryCodes => Page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = "Recovery codes" });

    public static async Task<AccountPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/account").ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Your account" })).ToBeVisibleAsync();
        return new AccountPage(page);
    }

    /// <summary>Chooses the interface language by its own name, such as "Français", and waits until it shows.</summary>
    public async Task ChooseLanguageAsync(string name)
    {
        await Page.GetByLabel("Language").SelectOptionAsync(new SelectOptionValue { Label = name });
        await Assertions.Expect(Page.Locator("html")).Not.ToHaveAttributeAsync("lang", "en");
    }

    public async Task AddPasskeyAsync(string name, string currentPassword)
    {
        var section = Section("Passkeys");
        await section.GetByLabel("Passkey name").FillAsync(name);
        await section.GetByLabel("Current password").FillAsync(currentPassword);
        await section.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add a passkey" }).ClickAsync();
        await Assertions.Expect(section.GetByRole(AriaRole.Cell, new LocatorGetByRoleOptions { Name = name })).ToBeVisibleAsync();
    }

    public ILocator Authenticator => Section("Authenticator app");

    public ILocator Passkeys => Section("Passkeys");

    /// <summary>The window that asks for the password and the second factor before one of the factors changes (ADR 0077).</summary>
    public ILocator IdentityCheck => Page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = "Confirm it is you" });

    /// <summary>Types the password, and a code when one is asked for, in the window that is open.</summary>
    public async Task ConfirmIdentityAsync(string password, string? field = null, string code = "")
    {
        await IdentityCheck.GetByLabel("Password").FillAsync(password);
        if (field is not null)
        {
            await IdentityCheck.GetByLabel(field).FillAsync(code);
        }

        await IdentityCheck.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Confirm" }).ClickAsync();
    }

    public async Task<string> StartAuthenticatorSetupAsync()
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Set up an authenticator app" }).ClickAsync();
        return await AuthenticatorKey.InnerTextAsync();
    }

    public async Task TurnOnAuthenticatorAsync(string code, string currentPassword)
    {
        var section = Section("Authenticator app");
        await section.GetByLabel("Code from the app").FillAsync(code);
        await section.GetByLabel("Current password").FillAsync(currentPassword);
        await section.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Turn on" }).ClickAsync();
    }

    public ILocator AppPasswords => Section("App passwords");

    public ILocator NewAppPassword => Page.GetByTestId("new-app-password");

    /// <summary>
    /// Creates an app password, limited to one folder when one is given, opening what <paramref name="opens"/> names when it
    /// is given, and returns it as shown, the one time it is.
    /// </summary>
    public async Task<string> CreateAppPasswordAsync(string name, string currentPassword, string? folder = null, string? opens = null)
    {
        var section = AppPasswords;
        await section.GetByLabel("Name", new LocatorGetByLabelOptions { Exact = true }).FillAsync(name);
        if (opens is not null)
        {
            await section.GetByLabel("What it opens").SelectOptionAsync(new SelectOptionValue { Label = opens });
        }

        if (folder is not null)
        {
            var picker = await OpenAppPasswordPickerAsync();
            foreach (var step in folder.Split('/'))
            {
                await picker.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = $"Open {step}", Exact = true }).ClickAsync();
            }

            await picker.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Choose this folder", Exact = true }).ClickAsync();
        }

        await section.GetByLabel("Current password").FillAsync(currentPassword);
        await section.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Create an app password" }).ClickAsync();
        await Assertions.Expect(NewAppPassword).ToBeVisibleAsync();
        return await NewAppPassword.InnerTextAsync();
    }

    /// <summary>Opens the window that picks what an app password is limited to.</summary>
    public async Task<ILocator> OpenAppPasswordPickerAsync()
    {
        await AppPasswords.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Choose a folder or a file", Exact = true }).ClickAsync();
        var picker = Page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = "Choose a folder or a file", Exact = true });
        await Assertions.Expect(picker).ToBeVisibleAsync();
        return picker;
    }

    public ILocator AppPassword(string name) => AppPasswords.GetByRole(AriaRole.Listitem).Filter(new LocatorFilterOptions { HasText = name });

    public async Task RevokeAppPasswordAsync(string name)
    {
        var row = AppPasswords.GetByRole(AriaRole.Listitem).Filter(new LocatorFilterOptions { HasText = name });
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Revoke" }).ClickAsync();
        await ConfirmAsync("Revoke");
        await Assertions.Expect(row).ToHaveCountAsync(0);
    }

    public ILocator ApiTokens => Section("API tokens");

    public ILocator NewApiToken => Page.GetByTestId("new-api-token");

    public ILocator ApiToken(string name) => ApiTokens.GetByRole(AriaRole.Listitem).Filter(new LocatorFilterOptions { HasText = name });

    /// <summary>Creates an API token with one right and returns it as shown, the one time it is (ADR 0041).</summary>
    public async Task<string> CreateApiTokenAsync(string name, string scope, string currentPassword)
    {
        var section = ApiTokens;
        await section.GetByLabel("Name", new LocatorGetByLabelOptions { Exact = true }).FillAsync(name);
        await section.GetByLabel(scope).CheckAsync();
        await section.GetByLabel("Current password").FillAsync(currentPassword);
        await section.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Create an API token" }).ClickAsync();
        await Assertions.Expect(NewApiToken).ToBeVisibleAsync();
        return await NewApiToken.InnerTextAsync();
    }

    /// <summary>Revokes a token of the list and answers the question the screen asks first.</summary>
    public async Task RevokeApiTokenAsync(string name)
    {
        await ApiToken(name).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Revoke", Exact = true }).ClickAsync();
        await ConfirmAsync("Revoke");
        await Assertions.Expect(ApiToken(name)).ToHaveCountAsync(0);
    }

    /// <summary>The box that hides the account's presence in the chat from everyone (ADR 0038).</summary>
    public ILocator HidePresence => Section("Presence in the chat").GetByRole(AriaRole.Checkbox, new LocatorGetByRoleOptions { Name = "Hide my presence" });

    private ILocator Section(string heading) =>
        Page.Locator("section").Filter(new LocatorFilterOptions { Has = Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = heading }) });
}
