using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class SignInPage(IPage page) : BasePage(page)
{
    public ILocator Error => Page.GetByRole(AriaRole.Alert);

    public static async Task<SignInPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/sign-in").ToString());
        return new SignInPage(page);
    }

    public async Task SignInWithPasswordAsync(string userName, string password)
    {
        await Page.GetByLabel("User name").FillAsync(userName);
        await Page.GetByLabel("Password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Sign in", Exact = true }).ClickAsync();
    }

    public async Task EnterAuthenticatorCodeAsync(string code)
    {
        await Page.GetByLabel("Code from your authenticator app").FillAsync(code);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Continue" }).ClickAsync();
    }

    public Task SignInWithPasskeyAsync() =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Sign in with a passkey" }).ClickAsync();
}
