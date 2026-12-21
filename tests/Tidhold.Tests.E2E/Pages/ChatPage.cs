using Microsoft.Playwright;

namespace Tidhold.Tests.E2E.Pages;

/// <summary>Conversations with other accounts (ADR 0026).</summary>
public sealed class ChatPage(IPage page) : BasePage(page)
{
    public ILocator Messages => Page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = "Messages", Exact = true });

    public ILocator NavLink => Page.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link).Filter(new LocatorFilterOptions { HasText = "Chat" });

    public static async Task<ChatPage> OpenAsync(IPage page, Uri baseAddress)
    {
        await page.GotoAsync(new Uri(baseAddress, "#/chat").ToString());
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Chat", Exact = true })).ToBeVisibleAsync();
        return new ChatPage(page);
    }

    public async Task StartWithAsync(string userName)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "New conversation", Exact = true }).ClickAsync();
        await Page.GetByLabel("Find people or groups").FillAsync(userName);
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Search", Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Checkbox, new PageGetByRoleOptions { Name = userName, Exact = true }).CheckAsync();
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Start", Exact = true }).ClickAsync();
        await Assertions.Expect(Messages).ToBeVisibleAsync();
    }

    public async Task SendAsync(string text)
    {
        var box = Page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = "Message", Exact = true });
        await box.FillAsync(text);
        await box.PressAsync("Enter");
        await Assertions.Expect(box).ToHaveValueAsync(string.Empty);
    }

    /// <summary>The entry of the conversation with <paramref name="name"/> in the list.</summary>
    public ILocator Conversation(string name) => Page.GetByRole(AriaRole.List).GetByRole(AriaRole.Link).Filter(new LocatorFilterOptions { HasText = name });

    public Task OpenConversationAsync(string name) => Conversation(name).ClickAsync();

    public Task HideAsync() => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Hide", Exact = true }).ClickAsync();
}
