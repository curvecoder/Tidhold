using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The user's trash: deleted files, folders, calendars and address books, to restore or delete for good.</summary>
public sealed class TrashPage(IPage page) : BasePage(page)
{
    public ILocator Table => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Trash" });

    public ILocator Restored => Page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasText = "Restored to" });

    /// <summary>The notice of a calendar or an address book put back, with a link to Calendars and contacts (ADR 0048).</summary>
    public ILocator CollectionRestored => Page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasText = "is back in" });

    public static async Task<TrashPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/trash").ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Trash", Exact = true })).ToBeVisibleAsync();
        return new TrashPage(page);
    }

    public ILocator Row(string name) => Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = name });

    public ILocator Filter => Page.GetByRole(AriaRole.Searchbox, new PageGetByRoleOptions { Name = "Filter by name", Exact = true });

    public Task RestoreAsync(string name) =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Restore {name}", Exact = true }).ClickAsync();

    public async Task DeleteForeverAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Delete {name} for good", Exact = true }).ClickAsync();
        await ConfirmAsync("Delete for good");
    }

    public ILocator EmptyButton => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Empty trash", Exact = true });

    /// <summary>The same button while the trash is being emptied.</summary>
    public ILocator EmptyingButton => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Emptying the trash…", Exact = true });

    public async Task EmptyAsync()
    {
        await EmptyButton.ClickAsync();
        await ConfirmAsync("Empty trash");
    }
}
