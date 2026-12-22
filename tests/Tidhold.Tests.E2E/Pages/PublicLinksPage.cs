using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The page of every public link of the account: share links and drop links, extended or deleted from one place.</summary>
public sealed class PublicLinksPage(IPage page) : BasePage(page)
{
    public ILocator Table => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Public links", Exact = true });

    public ILocator Empty => Page.GetByText("You have no public link yet.");

    public static async Task<PublicLinksPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/links").ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Public links", Exact = true, Level = 2 })).ToBeVisibleAsync();
        return new PublicLinksPage(page);
    }

    /// <summary>The row of the link to <paramref name="name"/>, found by the name of its file or folder.</summary>
    public ILocator Row(string name) => Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { Has = Page.GetByText(name, new PageGetByTextOptions { Exact = true }) });

    public ILocator Kind(string name) => Row(name).GetByRole(AriaRole.Cell).Nth(1);

    public ILocator Expiry(string name) => Row(name).GetByRole(AriaRole.Cell).Nth(3);

    public ILocator State(string name) => Row(name).GetByRole(AriaRole.Cell).Nth(6);

    /// <summary>Chooses a new expiry day (yyyy-MM-dd) for the link to <paramref name="name"/> and saves it.</summary>
    public async Task ExtendAsync(string name, string day)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Extend the link to {name}", Exact = true }).ClickAsync();
        var form = Page.GetByRole(AriaRole.Form, new PageGetByRoleOptions { Name = $"New expiry of the link to {name}", Exact = true });
        await form.GetByLabel("New expiry").FillAsync(day);
        await form.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save", Exact = true }).ClickAsync();
        await Assertions.Expect(form).ToHaveCountAsync(0);
    }

    public async Task DeleteAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Delete the link to {name}", Exact = true }).ClickAsync();
        await ConfirmAsync("Delete");
        await Assertions.Expect(Row(name)).ToHaveCountAsync(0);
    }
}
