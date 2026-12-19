using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class HeaderBar(IPage page) : BasePage(page)
{
    public Task SignOutAsync() => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Sign out", Exact = true }).ClickAsync();
}
