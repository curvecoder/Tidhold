using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>Two accounts talking, each in their own browser (ADR 0026).</summary>
public sealed class ChatFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Send_WhenTheOtherPersonIsOnAnotherPage_ShowsTheUnreadCountThenTheMessageLive()
    {
        var ana = $"ana{Guid.NewGuid():N}"[..12];
        var bob = $"bob{Guid.NewGuid():N}"[..12];
        var (anaContext, anaPage) = await fixture.SignInNewUserAsync(ana);
        await using var _ = anaContext;
        var (bobContext, bobPage) = await fixture.SignInNewUserAsync(bob);
        await using var __ = bobContext;
        var anaChat = await ChatPage.OpenAsync(anaPage, fixture.BaseAddress);
        var bobChat = new ChatPage(bobPage);

        await anaChat.StartWithAsync(bob);
        await anaChat.SendAsync("Dinner at eight?");

        // Bob is on the files page: the number of unread messages appears in the menu without reloading.
        await Expect(bobChat.NavLink).ToContainTextAsync("1");
        await bobChat.NavLink.ClickAsync();
        await bobChat.OpenConversationAsync(ana);
        await Expect(bobChat.Messages).ToContainTextAsync("Dinner at eight?");
        await Expect(bobChat.NavLink).Not.ToContainTextAsync("1");

        // With the conversation open on both sides, the answer reaches Ana as it is sent.
        await bobChat.SendAsync("Yes, see you there");
        await Expect(anaChat.Messages).ToContainTextAsync("Yes, see you there");
    }

    [Fact]
    public async Task Hide_WhenTheOtherPersonWritesAgain_BringsTheConversationBack()
    {
        var cleo = $"cleo{Guid.NewGuid():N}"[..12];
        var dan = $"dan{Guid.NewGuid():N}"[..12];
        var (cleoContext, cleoPage) = await fixture.SignInNewUserAsync(cleo);
        await using var _ = cleoContext;
        var (danContext, danPage) = await fixture.SignInNewUserAsync(dan);
        await using var __ = danContext;
        var cleoChat = await ChatPage.OpenAsync(cleoPage, fixture.BaseAddress);
        await cleoChat.StartWithAsync(dan);

        await cleoChat.HideAsync();
        await Expect(cleoPage.GetByText("No conversation yet.")).ToBeVisibleAsync();

        // Dan stays in the conversation: what he writes reaches Cleo, whose list shows it again.
        await danPage.ReloadAsync();
        var danChat = await ChatPage.OpenAsync(danPage, fixture.BaseAddress);
        await danChat.OpenConversationAsync(cleo);
        await danChat.SendAsync("Still there?");
        await Expect(cleoChat.Conversation(dan)).ToBeVisibleAsync();
        await cleoChat.OpenConversationAsync(dan);
        await Expect(cleoChat.Messages).ToContainTextAsync("Still there?");
    }
}
