using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

public sealed class HomePageTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task HomePage_WhenServerIsReady_ShowsTitleAndReadyStatus()
    {
        var page = await fixture.Browser.NewPageAsync();
        var consoleErrors = new List<string>();
        page.Console += (_, message) =>
        {
            if (string.Equals(message.Type, "error", StringComparison.Ordinal))
            {
                consoleErrors.Add(message.Text);
            }
        };
        var home = new HomePage(page);

        await home.OpenAsync(fixture.BaseAddress);

        await Expect(home.Heading).ToBeVisibleAsync();
        await Expect(home.ServerReadiness).ToHaveTextAsync("Server ready");
        await Expect(home.ServerReadiness).ToHaveAttributeAsync("data-state", "ready");
        Assert.Empty(consoleErrors);
        await page.CloseAsync();
    }
}
