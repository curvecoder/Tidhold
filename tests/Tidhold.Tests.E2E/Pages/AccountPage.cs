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

    /// <summary>Creates an app password and returns it as shown, the one time it is.</summary>
    public async Task<string> CreateAppPasswordAsync(string name, string currentPassword)
    {
        var section = AppPasswords;
        await section.GetByLabel("Name", new LocatorGetByLabelOptions { Exact = true }).FillAsync(name);
        await section.GetByLabel("Current password").FillAsync(currentPassword);
        await section.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Create an app password" }).ClickAsync();
        await Assertions.Expect(NewAppPassword).ToBeVisibleAsync();
        return await NewAppPassword.InnerTextAsync();
    }

    public async Task RevokeAppPasswordAsync(string name)
    {
        var row = AppPasswords.GetByRole(AriaRole.Listitem).Filter(new LocatorFilterOptions { HasText = name });
        await row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Revoke" }).ClickAsync();
        await Assertions.Expect(row).ToHaveCountAsync(0);
    }

    /// <summary>The box that hides the account's presence in the chat from everyone (ADR 0038).</summary>
    public ILocator HidePresence => Section("Presence in the chat").GetByRole(AriaRole.Checkbox, new LocatorGetByRoleOptions { Name = "Hide my presence" });

    private ILocator Section(string heading) =>
        Page.Locator("section").Filter(new LocatorFilterOptions { Has = Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = heading }) });
}
