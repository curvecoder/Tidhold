using System.Text;
using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>What the interface keeps, asks or gives up when the user moves on while something is open or still running.</summary>
public sealed class InterruptedWorkFlowTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>
{
    [Fact]
    public async Task Delete_WhenTheUserGoesBackBeforeAnswering_AsksNothingAboutTheOtherFolder()
    {
        // The same name in both folders: an answer given after going back would delete the wrong file.
        var (files, folder) = await OpenOwnFolderAsync();
        await files.UploadAsync("notes.txt", [1]);
        await files.CreateFolderAsync("inside");
        await files.OpenFolderAsync("inside");
        await files.UploadAsync("notes.txt", [2]);

        await files.AskToDeleteAsync("notes.txt");
        await Expect(files.Confirmation).ToBeVisibleAsync();
        await files.Page.GoBackAsync();

        await Expect(files.FolderPath.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "inside", Exact = true })).ToHaveCountAsync(0);
        await Expect(files.FolderPath).ToContainTextAsync(folder);
        await Expect(files.Confirmation).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task TextEditor_WhenTheUserTypesDuringASave_KeepsTheNewTextUnsaved()
    {
        var (files, _) = await OpenOwnFolderAsync();
        await files.UploadAsync("todo.txt", Encoding.UTF8.GetBytes("first"));
        var editor = await TextEditorPanel.OpenAsync(files, "todo.txt");
        await using var saves = await HeldRequests.OfAsync(files.Page, "**/api/files/content?*", "PUT");
        await editor.ReplaceTextAsync("second");
        await editor.SaveAsync();
        await WaitForAsync(() => saves.Count == 1);

        await editor.ReplaceTextAsync("second and third");
        saves.Release();

        await Expect(editor.Status).ToHaveTextAsync("Unsaved changes");
        await editor.SaveAsync();
        await Expect(editor.Status).ToHaveTextAsync("Saved.");
        Encoding.UTF8.GetString(await files.DownloadAsync("todo.txt")).Should().Be("second and third");
    }

    [Fact]
    public async Task TextEditor_WhenTheUserLeavesWithUnsavedText_AsksFirst()
    {
        var (files, _) = await OpenOwnFolderAsync();
        await files.UploadAsync("todo.txt", Encoding.UTF8.GetBytes("first"));
        var editor = await TextEditorPanel.OpenAsync(files, "todo.txt");
        await editor.ReplaceTextAsync("changed");
        var address = files.Page.Url;

        await new SideBar(files.Page).OpenAsync("Shared");
        await Expect(editor.Confirmation).ToContainTextAsync("Close without saving your changes?");
        await editor.ConfirmAsync("Cancel");
        await Expect(editor.Text).ToHaveValueAsync("changed");
        files.Page.Url.Should().Be(address);

        await new SideBar(files.Page).OpenAsync("Shared");
        await editor.ConfirmAsync("Close without saving");
        await Expect(files.Page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Shared", Exact = true })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Share_WhileTheServerIsSlow_NamesTheFolderAndSaysItWaits()
    {
        var (files, _) = await OpenOwnFolderAsync();
        await files.CreateFolderAsync("slow-share");
        await using var requests = await HeldRequests.OfAsync(files.Page, "**/api/shares", "POST");

        await files.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Share slow-share", Exact = true }).ClickAsync();

        await Expect(files.SharePanel.GetByRole(AriaRole.Heading)).ToHaveTextAsync("Sharing slow-share");
        await Expect(files.SharePanel.GetByRole(AriaRole.Status)).ToHaveTextAsync("Loading who has access…");
        requests.Release();
        await Expect(files.SharePanel.GetByText("Nobody else has access yet.")).ToBeVisibleAsync();
        await Expect(files.SharePanel.GetByRole(AriaRole.Status)).ToBeHiddenAsync();
    }

    [Fact]
    public async Task GiveAccess_WhenOneOfTwoIsRefused_GivesTheOtherAndKeepsOnlyTheRefusedOne()
    {
        var (first, second) = (NewName("abel"), NewName("beth"));
        await (await fixture.SignInNewUserAsync(first)).Context.DisposeAsync();
        await (await fixture.SignInNewUserAsync(second)).Context.DisposeAsync();
        var (files, _) = await OpenOwnFolderAsync();
        await files.CreateFolderAsync("half-share");
        await files.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Share half-share", Exact = true }).ClickAsync();
        var asked = 0;
        await files.Page.RouteAsync("**/api/shares/*/grants", route => Interlocked.Increment(ref asked) == 1
            ? route.FulfillAsync(new RouteFulfillOptions { Status = 409, ContentType = "application/problem+json", Body = """{"title":"Not now.","status":409}""" })
            : route.ContinueAsync());

        await Choice(files, first).CheckAsync();
        await Choice(files, second).CheckAsync();
        await files.SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Give access" }).ClickAsync();

        await Expect(files.SharePanel.GetByRole(AriaRole.Cell, new LocatorGetByRoleOptions { Name = second, Exact = true })).ToBeVisibleAsync();
        await Expect(files.SharePanel.GetByRole(AriaRole.Alert).Filter(new LocatorFilterOptions { HasText = first })).ToBeVisibleAsync();
        await Expect(Choice(files, first)).ToBeCheckedAsync();
        await files.Page.UnrouteAsync("**/api/shares/*/grants");
        await files.SharePanel.GetByLabel("Right to give").SelectOptionAsync(new SelectOptionValue { Label = "Can edit" });
        await files.SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Give access" }).ClickAsync();
        await Expect(files.SharePanel.GetByLabel($"Right of {first}")).ToHaveValueAsync("write");
        await Expect(files.SharePanel.GetByLabel($"Right of {second}")).ToHaveValueAsync("read");
    }

    [Fact]
    public async Task GiveAccess_WhenAManagerOpensTheShare_DoesNotOfferItsOwner()
    {
        var (owner, manager) = (NewName("olga"), NewName("mark"));
        var (managerContext, managerPage) = await fixture.SignInNewUserAsync(manager);
        await using var _1 = managerContext;
        var (ownerContext, ownerPage) = await fixture.SignInNewUserAsync(owner);
        await using var _2 = ownerContext;
        var files = await FilesPage.OpenAsync(ownerPage, fixture.BaseAddress);
        await files.CreateFolderAsync("managed-share");
        await files.ShareAsync("managed-share", manager, "Can edit and share");
        var shared = await SharedPage.OpenAsync(managerPage, fixture.BaseAddress);

        await ManageButton(shared, "managed-share").ClickAsync();

        var panel = managerPage.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Sharing", Exact = true });
        await Expect(panel.GetByRole(AriaRole.Checkbox).First).ToBeVisibleAsync();
        await Expect(panel.GetByRole(AriaRole.Checkbox, new LocatorGetByRoleOptions { Name = owner, Exact = true })).ToHaveCountAsync(0);
    }

    private static ILocator Choice(FilesPage files, string name) =>
        files.SharePanel.GetByRole(AriaRole.Checkbox, new LocatorGetByRoleOptions { Name = name, Exact = true });

    [Fact]
    public async Task ManageShare_WhenAnotherShareIsChosen_ShowsThatOne()
    {
        var userName = NewName("zoe");
        var (context, _) = await fixture.SignInNewUserAsync(userName);
        await using var _1 = context;
        var (files, _) = await OpenOwnFolderAsync();
        await files.CreateFolderAsync("first-share");
        await files.CreateFolderAsync("second-share");
        await files.ShareAsync("first-share", userName, "Can view");
        await files.ShareAsync("second-share", userName, "Can view");
        var shared = await SharedPage.OpenAsync(files.Page, fixture.BaseAddress);
        var panel = files.Page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Sharing", Exact = false });

        await ManageButton(shared, "first-share").ClickAsync();
        await Expect(panel.GetByRole(AriaRole.Heading, new LocatorGetByRoleOptions { Level = 3 })).ToContainTextAsync("first-share");
        await ManageButton(shared, "second-share").ClickAsync();

        await Expect(panel.GetByRole(AriaRole.Heading, new LocatorGetByRoleOptions { Level = 3 })).ToContainTextAsync("second-share");
    }

    [Fact]
    public async Task SignOutEverywhere_WhenUploadsFailed_LeavesNothingForTheNextPerson()
    {
        var userName = NewName("max");
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await page.RouteAsync("**/api/files/content?*", route => route.AbortAsync());
        await files.ChooseFilesAsync(new FilePayload { Name = "private.txt", MimeType = "text/plain", Buffer = [1] });
        await Expect(files.Uploads).ToContainTextAsync("private.txt");

        await new HeaderBar(page).Banner.GetByRole(AriaRole.Searchbox).FillAsync("something private");
        await page.GotoAsync(new Uri(fixture.BaseAddress, "#/account").ToString());
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Sign out everywhere", Exact = true }).ClickAsync();
        await files.ConfirmAsync("Sign out everywhere");
        await Expect(page.GetByLabel("User name")).ToBeVisibleAsync();
        await SignInAgainAsync(page);

        await Expect(files.Uploads).ToHaveCountAsync(0);
        await Expect(new HeaderBar(page).Banner.GetByRole(AriaRole.Searchbox)).ToHaveValueAsync(string.Empty);
    }

    [Fact]
    public async Task Chat_WhenTheReaderLeftTheScreen_CountsTheNextMessageAsUnread()
    {
        var (writer, reader, readerName, contexts) = await StartConversationAsync();
        await using var _ = contexts;
        await reader.OpenConversationAsync(readerName);
        await new SideBar(reader.Page).OpenAsync("Shared");

        await writer.SendAsync("Are you still there?");

        await Expect(reader.NavLink).ToContainTextAsync("1");
    }

    [Fact]
    public async Task Chat_WhenEnterIsPressedTwice_SendsTheMessageOnce()
    {
        var (writer, _, _, contexts) = await StartConversationAsync();
        await using var _1 = contexts;
        await using var posts = await HeldRequests.OfAsync(writer.Page, "**/api/chat/conversations/*/messages", "POST");
        var box = writer.Page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = "Message", Exact = true });
        await box.FillAsync("once");
        await WaitUntilReadyToSendAsync(writer.Page);

        await box.PressAsync("Enter");
        await box.PressAsync("Enter");
        await box.FillAsync("the next one");
        posts.Release();

        await Expect(writer.Messages.GetByText("once", new LocatorGetByTextOptions { Exact = true })).ToHaveCountAsync(1);
        await Expect(box).ToHaveValueAsync("the next one");
        posts.Count.Should().Be(1);
    }

    [Fact]
    public async Task Chat_WhenAMessageIsRefusedWhileTheNextIsTyped_KeepsBoth()
    {
        var (writer, _, _, contexts) = await StartConversationAsync();
        await using var _1 = contexts;
        await using var posts = await HeldRequests.OfAsync(writer.Page, "**/api/chat/conversations/*/messages", "POST");
        var box = writer.Page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = "Message", Exact = true });
        await box.FillAsync("first");
        await WaitUntilReadyToSendAsync(writer.Page);
        await box.PressAsync("Enter");
        await box.FillAsync("second");

        posts.Refuse();

        await Expect(box).ToHaveValueAsync("first\nsecond");
    }

    [Fact]
    public async Task Chat_WhenTheWriterOpensAnotherConversation_LeavesTheTextInItsOwn()
    {
        var (writer, _, _, contexts) = await StartConversationAsync();
        await using var _1 = contexts;
        var first = writer.Page.Url;
        await using var posts = await HeldRequests.OfAsync(writer.Page, "**/api/chat/conversations/*/messages", "POST");
        var box = writer.Page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = "Message", Exact = true });
        await box.FillAsync("not for the others");
        await WaitUntilReadyToSendAsync(writer.Page);
        await box.PressAsync("Enter");
        await WaitForAsync(() => posts.Count == 1);

        // Any other address of the chat: the screen stays, and the conversation changes.
        await writer.Page.EvaluateAsync("() => { location.hash = '#/chat/33333333-3333-3333-3333-333333333333' }");
        posts.Refuse();
        await writer.Page.WaitForTimeoutAsync(300);
        (await box.CountAsync() == 0 || (await box.InputValueAsync()).Length == 0).Should().BeTrue();
        await writer.Page.EvaluateAsync("address => { location.href = address }", first);

        await Expect(box).ToHaveValueAsync("not for the others");
    }

    [Fact]
    public async Task TextEditor_WhenTheSessionEnds_KeepsTheTextUntilTheUserClosesIt()
    {
        var userName = NewName("eva");
        var (context, page) = await fixture.SignInNewUserAsync(userName);
        await using var _ = context;
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.UploadAsync("todo.txt", Encoding.UTF8.GetBytes("first"));
        var editor = await TextEditorPanel.OpenAsync(files, "todo.txt");
        await editor.ReplaceTextAsync("written before the session ended");
        await context.ClearCookiesAsync();
        await page.RouteAsync("**/api/files/content?*", route => route.FulfillAsync(new RouteFulfillOptions { Status = 401 }));

        await editor.SaveAsync();

        await Expect(page.GetByText("Your session has ended and this text is not saved.")).ToBeVisibleAsync();
        await Expect(editor.Text).ToHaveValueAsync("written before the session ended");

        await new SideBar(page).OpenAsync("Shared");
        await editor.ConfirmAsync("Close without saving");
        await Expect(page.GetByLabel("User name")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task DeleteLink_WhenTheServerRefuses_KeepsTheReasonOnScreen()
    {
        var (files, _) = await OpenOwnFolderAsync();
        var name = NewName("doc") + ".txt";
        await files.UploadAsync(name, [1]);
        await files.CreateLinkAsync(name);
        var links = await PublicLinksPage.OpenAsync(files.Page, fixture.BaseAddress);
        await using var requests = await HeldRequests.OfDeletesAsync(links.Page, "**/api/links/*");
        requests.Refuse();

        await links.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Delete the link to {name}", Exact = true }).ClickAsync();

        // The list is read again after the refusal, and that must not take the reason away.
        await links.Page.RunAndWaitForResponseAsync(
            () => links.ConfirmAsync("Delete"),
            response => response.Url.EndsWith("/api/links/overview", StringComparison.Ordinal) && string.Equals(response.Request.Method, "GET", StringComparison.Ordinal));

        await Expect(links.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("A file could not be deleted.");
        await Expect(links.Row(name)).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Viewer_WhenTabIsPressedPastTheLastButton_KeepsTheFocusInside()
    {
        var (files, _) = await OpenOwnFolderAsync();
        await files.UploadAsync("a.jpg", [1]);
        await files.FileLink("a.jpg").ClickAsync();
        await Expect(files.Viewer).ToBeVisibleAsync();

        for (var press = 0; press < 8; press++)
        {
            await files.Page.Keyboard.PressAsync("Tab");
            var inThePage = await files.Page.EvaluateAsync<bool>("() => document.activeElement !== document.body && document.activeElement.closest('dialog') === null");
            inThePage.Should().BeFalse("the page behind the viewer is out of reach");
        }

        await files.Page.Keyboard.PressAsync("Escape");
        await Expect(files.Viewer).ToHaveCountAsync(0);
        await Expect(files.FileLink("a.jpg")).ToBeFocusedAsync();
    }

    // Enter does nothing while the message before is still being sent.
    private static Task WaitUntilReadyToSendAsync(IPage page) =>
        Expect(page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Send", Exact = true })).ToBeEnabledAsync();

    private static string NewName(string prefix) => $"{prefix}{Guid.NewGuid():N}"[..12];

    private static ILocator ManageButton(SharedPage shared, string folder) =>
        shared.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Manage access to {folder}", Exact = true });

    private static async Task WaitForAsync(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), limit.Token);
        }
    }

    // Another account on the same tab, as on a family computer.
    private async Task SignInAgainAsync(IPage page)
    {
        var next = NewName("eva");
        var password = $"{next}-{Guid.NewGuid():N}";
        await using (var other = await fixture.NewContextAsync())
        {
            await fixture.InviteAndChoosePasswordAsync(await other.NewPageAsync(), next, next, password);
        }

        await new SignInPage(page).SignInWithPasswordAsync(next, password);
        await Expect(new HeaderBar(page).AccountButton).ToBeVisibleAsync();
    }

    private async Task<(ChatPage Writer, ChatPage Reader, string WriterName, ContextPair Contexts)> StartConversationAsync()
    {
        var writerName = NewName("lea");
        var readerName = NewName("tom");
        var (writerContext, writerPage) = await fixture.SignInNewUserAsync(writerName);
        var (readerContext, readerPage) = await fixture.SignInNewUserAsync(readerName);
        var writer = await ChatPage.OpenAsync(writerPage, fixture.BaseAddress);
        await writer.StartWithAsync(readerName);
        await writer.SendAsync("Hello");
        var reader = await ChatPage.OpenAsync(readerPage, fixture.BaseAddress);
        return (writer, reader, writerName, new ContextPair(writerContext, readerContext));
    }

    private async Task<(FilesPage Files, string Folder)> OpenOwnFolderAsync()
    {
        var page = await fixture.GetAdministratorPageAsync();
        var folder = $"work-{Guid.NewGuid():N}";
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        await files.ClearFinishedUploadsAsync();
        await files.CreateFolderAsync(folder);
        await files.OpenFolderAsync(folder);
        return (files, folder);
    }

    /// <summary>The browsers of two people, closed together.</summary>
    private sealed class ContextPair(IBrowserContext first, IBrowserContext second) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await first.DisposeAsync();
            await second.DisposeAsync();
        }
    }
}
