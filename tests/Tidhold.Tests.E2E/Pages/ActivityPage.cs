using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>The activity feed and the item that leads to it in the navigation, with its unread count.</summary>
public sealed class ActivityPage(IPage page) : BasePage(page)
{
    public ILocator Entries => Page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = "Activity" }).GetByRole(AriaRole.Listitem);

    /// <summary>The navigation item while it shows <paramref name="count"/> unread entries.</summary>
    public static ILocator NavigationWithUnread(IPage page, int count) =>
        page.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = $"Activity, {count} unread", Exact = true });

    /// <summary>The navigation item while it shows no unread count.</summary>
    public static ILocator NavigationWithoutUnread(IPage page) =>
        page.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Activity", Exact = true });

    public static async Task<ActivityPage> OpenFromNavigationAsync(IPage page, int unread)
    {
        await NavigationWithUnread(page, unread).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Activity", Exact = true })).ToBeVisibleAsync();
        return new ActivityPage(page);
    }
}
