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

    /// <summary>Starts a conversation with the people named, picked from the list of people one may write to.</summary>
    public async Task StartWithAsync(string[] names, string? title = null)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "New conversation", Exact = true }).ClickAsync();
        var form = Page.GetByRole(AriaRole.Form, new PageGetByRoleOptions { Name = "New conversation", Exact = true });
        await PickAsync(form, names);
        if (title is not null)
        {
            await form.GetByLabel("Name (optional)").FillAsync(title);
        }

        await form.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Start", Exact = true }).ClickAsync();
        // The form closes once the server answered. A conversation already open keeps its messages on screen until then,
        // so waiting for them alone would let the next message go to the previous conversation.
        await Assertions.Expect(form).ToHaveCountAsync(0);
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = title ?? names[0], Exact = title is not null })).ToBeVisibleAsync();
        await Assertions.Expect(Messages).ToBeVisibleAsync();
    }

    public Task StartWithAsync(string name) => StartWithAsync([name]);

    /// <summary>The line of <paramref name="name"/> in the list of people a new conversation offers.</summary>
    public async Task<ILocator> OfferedPersonAsync(string name)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "New conversation", Exact = true }).ClickAsync();
        var form = Page.GetByRole(AriaRole.Form, new PageGetByRoleOptions { Name = "New conversation", Exact = true });
        await form.GetByLabel("Filter by name").FillAsync(name);
        return form.GetByRole(AriaRole.Listitem).Filter(new LocatorFilterOptions { Has = Page.GetByRole(AriaRole.Checkbox, new PageGetByRoleOptions { Name = name, Exact = true }) });
    }

    public async Task InviteAsync(params string[] names)
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Invite", Exact = true }).ClickAsync();
        var form = Page.GetByRole(AriaRole.Form, new PageGetByRoleOptions { Name = "Invite", Exact = true });
        await PickAsync(form, names);
        await form.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add to the conversation", Exact = true }).ClickAsync();
        await Assertions.Expect(form).ToHaveCountAsync(0);
    }

    public async Task LeaveAsync()
    {
        await Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Leave", Exact = true }).ClickAsync();
        await ConfirmAsync("Leave");
    }

    public async Task RemoveAsync(string name)
    {
        await Members.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = $"Remove {name}", Exact = true }).ClickAsync();
        await ConfirmAsync("Remove");
    }

    public Task RejoinAsync(string conversationName) =>
        Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Come back to {conversationName}", Exact = true }).ClickAsync();

    public ILocator HiddenConversations => Page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = "Hidden conversations", Exact = true });

    public Task ShowAgainAsync(string conversationName) =>
        HiddenConversations.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = $"Show {conversationName} again", Exact = true }).ClickAsync();

    public ILocator Members => Page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = "Members", Exact = true });

    private static async Task PickAsync(ILocator form, string[] names)
    {
        foreach (var name in names)
        {
            await form.GetByLabel("Filter by name").FillAsync(name);
            await form.GetByRole(AriaRole.Checkbox, new LocatorGetByRoleOptions { Name = name, Exact = true }).CheckAsync();
        }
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

    // Waiting for the heading keeps a message typed next from going to the conversation shown before.
    public async Task OpenConversationAsync(string name)
    {
        await Conversation(name).ClickAsync();
        await Assertions.Expect(Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = name })).ToBeVisibleAsync();
    }

    public Task HideAsync() => Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Hide", Exact = true }).ClickAsync();
}
