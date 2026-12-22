using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The user's trash: deleted files and folders, to restore or delete for good.</summary>
public sealed class TrashPage(IPage page) : BasePage(page)
{
    public ILocator Table => Page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Trash" });

    public ILocator Restored => Page.GetByRole(AriaRole.Status).Filter(new LocatorFilterOptions { HasText = "Restored to" });

    public static async Task<TrashPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/trash").ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Trash", Exact = true })).ToBeVisibleAsync();
        return new TrashPage(page);
    }

    public ILocator Row(string name) => Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = name });

    public Task RestoreAsync(string name) =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Restore {name}", Exact = true }).ClickAsync();

    public async Task DeleteForeverAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Delete {name} for good", Exact = true }).ClickAsync();
        await ConfirmAsync("Delete for good");
    }

    public ILocator EmptyButton => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Empty trash", Exact = true });

    public async Task EmptyAsync()
    {
        await EmptyButton.ClickAsync();
        await ConfirmAsync("Empty trash");
    }
}
