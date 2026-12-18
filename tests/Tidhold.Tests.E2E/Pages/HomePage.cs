using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

public sealed class HomePage(IPage page) : BasePage(page)
{
    public ILocator Heading => Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Tidhold", Level = 1 });

    public ILocator ServerReadiness => Page.GetByTestId("server-readiness");

    public Task<IResponse?> OpenAsync(Uri baseAddress) => Page.GotoAsync(baseAddress.ToString());
}
