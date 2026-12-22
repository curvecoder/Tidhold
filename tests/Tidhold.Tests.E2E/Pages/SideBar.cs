using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The side bar: the sections of the interface in groups, and the storage gauge at its foot.</summary>
public sealed class SideBar(IPage page) : BasePage(page)
{
    public ILocator Navigation => Page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = "Main", Exact = true });

    public ILocator StorageGauge => Page.GetByTestId("storage-gauge");

    /// <summary>An item of the side bar, found by its exact name.</summary>
    public ILocator Item(string name) => Navigation.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = name, Exact = true });

    public Task OpenAsync(string name) => Item(name).ClickAsync();
}
