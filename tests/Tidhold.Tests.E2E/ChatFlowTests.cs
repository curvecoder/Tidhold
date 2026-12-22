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

    [Fact]
    public async Task Hide_WhenAGroupIsHiddenThenShownAgain_ReopensItWithoutANewMessage()
    {
        var eli = $"eli{Guid.NewGuid():N}"[..12];
        var fay = $"fay{Guid.NewGuid():N}"[..12];
        var gus = $"gus{Guid.NewGuid():N}"[..12];
        var (eliContext, eliPage) = await fixture.SignInNewUserAsync(eli);
        await using var _ = eliContext;
        var (fayContext, _) = await fixture.SignInNewUserAsync(fay);
        await using var __ = fayContext;
        var (gusContext, _) = await fixture.SignInNewUserAsync(gus);
        await using var ___ = gusContext;
        var title = $"Band {Guid.NewGuid():N}"[..13];
        var chat = await ChatPage.OpenAsync(eliPage, fixture.BaseAddress);
        await chat.StartWithAsync([fay, gus], title);
        await chat.SendAsync("Rehearsal on Friday");

        await chat.HideAsync();
        await Expect(chat.Conversation(title)).ToHaveCountAsync(0);
        await Expect(chat.HiddenConversations).ToContainTextAsync(title);
        await chat.ShowAgainAsync(title);

        await Expect(chat.HiddenConversations).ToHaveCountAsync(0);
        await Expect(chat.Conversation(title)).ToBeVisibleAsync();
        await Expect(chat.Messages).ToContainTextAsync("Rehearsal on Friday");
    }

    [Fact]
    public async Task Leave_WhenAMemberLeavesAGroupThenComesBack_TheOthersReadBothNotices()
    {
        var ana = $"ana{Guid.NewGuid():N}"[..12];
        var bob = $"bob{Guid.NewGuid():N}"[..12];
        var cleo = $"cleo{Guid.NewGuid():N}"[..12];
        var (anaContext, anaPage) = await fixture.SignInNewUserAsync(ana);
        await using var _ = anaContext;
        var (bobContext, bobPage) = await fixture.SignInNewUserAsync(bob);
        await using var __ = bobContext;
        var (cleoContext, _) = await fixture.SignInNewUserAsync(cleo);
        await using var ___ = cleoContext;
        var title = $"Trip {Guid.NewGuid():N}"[..13];
        var anaChat = await ChatPage.OpenAsync(anaPage, fixture.BaseAddress);
        await anaChat.StartWithAsync([bob, cleo], title);
        await anaChat.SendAsync("Who brings the tent?");
        var bobChat = await ChatPage.OpenAsync(bobPage, fixture.BaseAddress);
        await bobChat.OpenConversationAsync(title);

        await bobChat.LeaveAsync();
        await Expect(anaChat.Messages).ToContainTextAsync($"{bob} left the conversation");
        await Expect(bobChat.Conversation(title)).ToHaveCountAsync(0);
        await bobChat.RejoinAsync(title);

        await Expect(anaChat.Messages).ToContainTextAsync($"{bob} came back to the conversation");
        await Expect(bobChat.Messages).ToContainTextAsync($"{bob} left the conversation");
    }

    [Fact]
    public async Task Remove_WhenTheCreatorRemovesAMember_TheyLoseItUntilInvitedAgain()
    {
        var dan = $"dan{Guid.NewGuid():N}"[..12];
        var eve = $"eve{Guid.NewGuid():N}"[..12];
        var finn = $"finn{Guid.NewGuid():N}"[..12];
        var (danContext, danPage) = await fixture.SignInNewUserAsync(dan);
        await using var _ = danContext;
        var (eveContext, evePage) = await fixture.SignInNewUserAsync(eve);
        await using var __ = eveContext;
        var (finnContext, _) = await fixture.SignInNewUserAsync(finn);
        await using var ___ = finnContext;
        var title = $"Plans {Guid.NewGuid():N}"[..14];
        var danChat = await ChatPage.OpenAsync(danPage, fixture.BaseAddress);
        await danChat.StartWithAsync([eve, finn], title);
        await danChat.SendAsync("Saturday at ten?");
        var eveChat = await ChatPage.OpenAsync(evePage, fixture.BaseAddress);
        await Expect(eveChat.Conversation(title)).ToBeVisibleAsync();

        await danChat.RemoveAsync(eve);
        await Expect(danChat.Messages).ToContainTextAsync($"{dan} removed {eve}");
        await Expect(eveChat.Conversation(title)).ToHaveCountAsync(0);
        await danChat.InviteAsync(eve);

        await Expect(danChat.Messages).ToContainTextAsync($"{dan} invited {eve}");
        await Expect(eveChat.Conversation(title)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Directory_WhenTheOtherPersonHasAPageOpen_ShowsThemOnline()
    {
        var gus = $"gus{Guid.NewGuid():N}"[..12];
        var hana = $"hana{Guid.NewGuid():N}"[..12];
        var (gusContext, gusPage) = await fixture.SignInNewUserAsync(gus);
        await using var _ = gusContext;
        var (hanaContext, _) = await fixture.SignInNewUserAsync(hana);
        await using var __ = hanaContext;
        var gusChat = await ChatPage.OpenAsync(gusPage, fixture.BaseAddress);

        var offered = await gusChat.OfferedPersonAsync(hana);

        await Expect(offered).ToContainTextAsync("online");
    }
}
