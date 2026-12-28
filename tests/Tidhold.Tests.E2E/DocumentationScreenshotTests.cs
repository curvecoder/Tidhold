using AwesomeAssertions;
using Microsoft.Playwright;
using Tidhold.Tests.E2E.Documentation;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E;

/// <summary>
/// Writes the screenshots of the user guide into docs/images/screens, in English and in French, each one plain and with
/// numbered markers. It fills a fresh instance with the files of a family first. Run by hand after a change of the
/// interface: the trait keeps it out of verify.ps1, since it rewrites files of the repository.
/// <code>dotnet test --project tests/Tidhold.Tests.E2E --filter-class Tidhold.Tests.E2E.DocumentationScreenshotTests</code>
/// </summary>
[Trait("Category", "Documentation")]
public sealed class DocumentationScreenshotTests(TidholdE2EFixture fixture) : IClassFixture<TidholdE2EFixture>, IDisposable
{
    private const string IphoneAgent =
        "Mozilla/5.0 (iPhone; CPU iPhone OS 18_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Mobile/15E148 Safari/604.1";

    private static readonly string[] Screens =
    [
        "sign-in", "files", "new-menu", "move-picker", "gallery", "viewer", "player", "uploads", "share-panel", "link-panel", "drop-link-panel", "public-link-page",
        "drop-link-page", "shared", "links-page", "trash", "versions", "search", "activity", "chat", "account", "phone-files", "phone-menu", "phone-links", "phone-account",
        "admin-users", "user-details", "groups", "storage", "blocked-networks", "allowed-networks", "settings",
        "diagnostics",
    ];

    private readonly FamilySeeder _seeder = new(fixture);

    [Fact]
    public async Task CaptureScreens_WhenRunByHand_WritesEveryImageInEachLanguage()
    {
        var family = await _seeder.SeedAsync();

        foreach (var language in new[] { "en", "fr" })
        {
            var texts = ScreenTexts.Load(language);
            var camera = new ScreenCamera(language);
            await UseLanguageAsync(family.Claire, texts);
            await UseLanguageAsync(family.Administrator, texts);
            await CaptureVisitorScreensAsync(family, texts, camera);
            await CaptureFileScreensAsync(family.Claire, texts, camera);
            await CaptureSharingScreensAsync(family.Claire, texts, camera);
            await CapturePersonalScreensAsync(family, texts, camera);
            await CapturePhoneScreensAsync(family, texts, camera);
            await CaptureAdministrationScreensAsync(family.Administrator, texts, camera);
        }

        var missing = Screens.SelectMany(screen => new[] { "en", "fr" }.SelectMany(language => new[] { $"{screen}.{language}.png", $"{screen}-annotated.{language}.png" }))
            .Where(name => !File.Exists(Path.Combine(ScreenCamera.ImagesFolder, name)));
        missing.Should().BeEmpty();
    }

    public void Dispose() => _seeder.ExternalDisk.Dispose();

    private static string Locale(ScreenTexts texts) => texts.IsFrench ? "fr-FR" : "en-US";

    private static ILocator Button(IPage page, string name) => page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = name, Exact = true });

    private static ILocator Field(IPage page, string label) => page.GetByLabel(label, new PageGetByLabelOptions { Exact = true });

    // The name of a list wrapped in its label also holds the text of the chosen option, so it is matched from its start.
    private static ILocator Picker(IPage page, string label) => page.GetByLabel(label);

    private static ILocator Heading(IPage page, string name) => page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = name, Exact = true });

    private static ILocator Region(IPage page, string name) => page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = name, Exact = true });

    private static ILocator Table(IPage page, string name) => page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = name, Exact = true });

    private static ILocator AccountButton(IPage page) =>
        page.GetByRole(AriaRole.Banner).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Claire Martin", Exact = true });

    private static ILocator SideBar(IPage page, ScreenTexts texts) =>
        page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = texts.T("app.nav.label"), Exact = true });

    private static ILocator MenuItem(IPage page, string name) =>
        page.GetByRole(AriaRole.Menu).GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = name, Exact = true });

    private static ILocator Row(ILocator table, string text) => table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = text });

    private async Task OpenAsync(IPage page, string route, ILocator ready)
    {
        await page.GotoAsync(new Uri(fixture.BaseAddress, route).ToString());
        await Expect(ready).ToBeVisibleAsync();
    }

    private async Task UseLanguageAsync(IPage page, ScreenTexts texts)
    {
        await page.GotoAsync(new Uri(fixture.BaseAddress, "#/account").ToString());
        await page.Locator("label.language select").SelectOptionAsync(new SelectOptionValue { Label = texts.LanguageName });
        await Expect(page.Locator("html")).ToHaveAttributeAsync("lang", texts.Language);
        await page.ReloadAsync();
    }

    private async Task SignInAsync(IPage page, ScreenTexts texts, string userName, string password)
    {
        await OpenAsync(page, "#/sign-in", Heading(page, texts.T("sign-in.title")));
        await Field(page, texts.T("sign-in.user-name")).FillAsync(userName);
        await Field(page, texts.T("sign-in.password")).FillAsync(password);
        await Button(page, texts.T("sign-in.submit")).ClickAsync();
        await Expect(AccountButton(page)).ToBeVisibleAsync();
    }

    private async Task CaptureVisitorScreensAsync(Family family, ScreenTexts texts, ScreenCamera camera)
    {
        await using var context = await _seeder.NewContextAsync(Locale(texts));
        var page = await context.NewPageAsync();

        await OpenAsync(page, "#/sign-in", Heading(page, texts.T("sign-in.title")));
        await camera.CaptureAsync(page, "sign-in",
        [
            Field(page, texts.T("sign-in.user-name")), Field(page, texts.T("sign-in.password")), Field(page, texts.T("sign-in.keep")),
            Button(page, texts.T("sign-in.submit")), Button(page, texts.T("sign-in.passkey")),
        ]);

        await page.GotoAsync(family.ReadLink);
        await Expect(page.Locator("ul.entries img").First).ToHaveJSPropertyAsync("complete", true);
        await camera.CaptureAsync(page, "public-link-page",
            [page.Locator("h1"), page.Locator("main a.button[download]"), page.Locator("ul.entries li.file").First, page.Locator("ul.entries a.download").First]);

        await page.GotoAsync(family.DropLink);
        await camera.CaptureAsync(page, "drop-link-page", [page.Locator("h1"), page.Locator("input#files"), page.Locator("main p.size"), page.Locator("main button[type=submit]")]);
    }

    private async Task CaptureFileScreensAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        var table = Table(page, texts.T("files.table"));
        await OpenAsync(page, "#/", table);
        var newButton = page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("files.new"), Exact = true });
        await camera.CaptureAsync(page, "files",
        [
            page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = texts.T("files.path") }),
            newButton,
            page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = texts.T("files.download-folder") }),
            Button(page, texts.T("files.view-gallery")),
            table.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = FamilySeeder.Photos, Exact = true }),
            Row(table, FamilySeeder.Holidays).Locator("div.actions"),
            page.GetByRole(AriaRole.Searchbox, new PageGetByRoleOptions { Name = texts.T("search.label") }),
            AccountButton(page),
            SideBar(page, texts),
            page.GetByTestId("storage-gauge"),
        ]);

        await newButton.ClickAsync();
        await camera.CaptureAsync(page, "new-menu",
        [
            MenuItem(page, texts.T("files.new-folder")), MenuItem(page, texts.T("files.new-text-file")), MenuItem(page, texts.T("files.upload-files")),
            MenuItem(page, texts.T("files.upload-folder")),
        ]);
        await page.Keyboard.PressAsync("Escape");
        await Expect(page.GetByRole(AriaRole.Menu)).ToHaveCountAsync(0);

        await CaptureMovePickerAsync(page, texts, camera);
        await CaptureGalleryAsync(page, texts, camera);
        await CapturePlayerAsync(page, texts, camera);
        await CaptureUploadsAsync(page, texts, camera);
        await CaptureVersionsAsync(page, texts, camera);
    }

    private static async Task CaptureMovePickerAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await Button(page, texts.T("entry.move-label", ("name", FamilySeeder.Holidays))).ClickAsync();
        var picker = page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = texts.T("picker.title", ("name", FamilySeeder.Holidays)), Exact = true });
        var folder = picker.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("picker.open", ("name", FamilySeeder.Papers)), Exact = true });
        await Expect(folder).ToBeVisibleAsync();
        await camera.CaptureAsync(page, "move-picker",
        [
            picker.GetByRole(AriaRole.Navigation),
            folder,
            picker.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("files.new-folder"), Exact = true }),
            picker.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("picker.move-here"), Exact = true }),
        ]);
        await page.Keyboard.PressAsync("Escape");
        await Expect(picker).ToHaveCountAsync(0);
    }

    private async Task CaptureGalleryAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await OpenAsync(page, "#/files/Photos%202026", Table(page, texts.T("files.table")));
        await Button(page, texts.T("files.view-gallery")).ClickAsync();
        var gallery = page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = texts.T("files.gallery") });
        await Expect(gallery.Locator("img").Last).ToHaveJSPropertyAsync("complete", true);
        await camera.CaptureAsync(page, "gallery",
        [
            Button(page, texts.T("files.view-list")),
            gallery.GetByRole(AriaRole.Listitem).First,
            page.GetByRole(AriaRole.Navigation, new PageGetByRoleOptions { Name = texts.T("files.path") }),
        ]);

        await gallery.GetByRole(AriaRole.Link).Filter(new LocatorFilterOptions { HasText = "Jardin.jpg" }).ClickAsync();
        var viewer = page.GetByRole(AriaRole.Dialog);
        await Expect(viewer.Locator("img")).ToHaveJSPropertyAsync("complete", true);
        await camera.CaptureAsync(page, "viewer",
        [
            viewer.Locator("p.title span.name"),
            viewer.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = texts.T("viewer.download", ("name", "Jardin.jpg")) }),
            viewer.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("viewer.close") }),
            viewer.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("viewer.previous") }),
            viewer.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("viewer.next") }),
        ]);
        await viewer.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("viewer.close") }).ClickAsync();
        await Button(page, texts.T("files.view-list")).ClickAsync();
    }

    // The music is paused at a set time, so that the bar shows the same position in every capture.
    private async Task CapturePlayerAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        var (first, _) = FamilySeeder.Songs[0];
        await OpenAsync(page, $"#/files/{Uri.EscapeDataString(FamilySeeder.Holidays)}/{FamilySeeder.Music}", Table(page, texts.T("files.table")));
        await Button(page, texts.T("entry.play-folder-label", ("name", first))).ClickAsync();
        var player = new MusicPlayer(page);
        await player.WaitUntilPlayingAsync(first);
        var bar = Region(page, texts.T("player.label"));
        await bar.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("player.pause"), Exact = true }).ClickAsync();
        await page.EvaluateAsync("() => { document.querySelector('[data-testid=player-audio]').currentTime = 63 }");
        await Expect(bar).ToContainTextAsync("1:03");
        await bar.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("player.queue"), Exact = true }).ClickAsync();
        var queue = Region(page, texts.T("player.queue"));
        var row = Row(Table(page, texts.T("files.table")), first);
        await camera.CaptureAsync(page, "player",
        [
            row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("entry.play-folder-label", ("name", first)) }),
            row.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("entry.enqueue-label", ("name", first)) }),
            queue.Locator("li[aria-current=true]"),
            queue.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("player.queue-clear"), Exact = true }),
            bar.Locator("div.controls"),
            bar.Locator("p.track"),
            bar.GetByRole(AriaRole.Slider, new LocatorGetByRoleOptions { Name = texts.T("player.seek") }),
            bar.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("player.queue"), Exact = true }),
            bar.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("player.stop"), Exact = true }),
        ]);
        await bar.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("player.stop"), Exact = true }).ClickAsync();
        await Expect(bar).ToHaveCountAsync(0);
    }

    private async Task CaptureUploadsAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await OpenAsync(page, "#/files/Papiers", Table(page, texts.T("files.table")));
        string[] fresh = texts.IsFrench ? ["Facture eau.pdf", "Carte grise.pdf"] : ["Facture électricité.pdf", "Carnet de santé.pdf"];
        await Field(page, texts.T("files.upload-files")).SetInputFilesAsync(
            fresh.Append(FamilySeeder.ShoppingList).Select(name => new FilePayload { Name = name, MimeType = "application/octet-stream", Buffer = [1, 2, 3] }));
        var uploads = Region(page, texts.T("upload-panel.label"));
        var replace = uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("upload-panel.replace-label", ("name", FamilySeeder.ShoppingList)) });
        // The list shows only the uploads that need the person. The button to clear the list appears once nothing waits.
        await Expect(uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("upload-panel.clear-finished") })).ToBeVisibleAsync();
        await camera.CaptureAsync(page, "uploads",
        [
            uploads.Locator("p.figure"), uploads.Locator("progress"), uploads.Locator("li[data-state=taken]"), replace,
            uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("upload-panel.clear-finished") }),
        ]);
        await uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("upload-panel.clear-finished") }).ClickAsync();
        await Expect(uploads).ToHaveCountAsync(0);
    }

    private static async Task CaptureVersionsAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await Button(page, texts.T("entry.versions-label", ("name", FamilySeeder.ShoppingList))).ClickAsync();
        var panel = Region(page, texts.T("versions.label"));
        var latest = panel.Locator("ul.versions > li").First;
        await Expect(panel.Locator("ul.versions > li")).ToHaveCountAsync(2);
        await camera.CaptureAsync(page, "versions",
        [
            panel.GetByText(texts.T("versions.kept-for", ("days", "30"))), latest.Locator("span.figure"), latest.Locator("a.button"),
            latest.GetByRole(AriaRole.Button).Nth(0), latest.GetByRole(AriaRole.Button).Nth(1),
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("versions.close"), Exact = true }),
        ]);
        await panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("versions.close"), Exact = true }).ClickAsync();
    }

    private async Task CaptureSharingScreensAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await OpenAsync(page, "#/", Table(page, texts.T("files.table")));
        await Button(page, texts.T("entry.share-label", ("name", FamilySeeder.Holidays))).ClickAsync();
        var share = Region(page, texts.T("share-panel.label"));
        var people = share.GetByRole(AriaRole.Group, new LocatorGetByRoleOptions { Name = texts.T("chat.people"), Exact = true });
        await people.GetByRole(AriaRole.Checkbox).First.CheckAsync();
        await camera.CaptureAsync(page, "share-panel",
        [
            share.GetByRole(AriaRole.Table, new LocatorGetByRoleOptions { Name = texts.T("share-panel.people") }),
            Field(page, texts.T("share-panel.right-of", ("name", "Paul Martin"))),
            Button(page, texts.T("share-panel.remove-label", ("name", "Paul Martin"))),
            share.GetByLabel(texts.T("chat.filter"), new LocatorGetByLabelOptions { Exact = true }),
            people,
            Picker(page, texts.T("share-panel.right-to-give")),
            share.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("share-panel.give-access"), Exact = true }),
            share.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("share-panel.stop"), Exact = true }),
        ]);
        await share.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("share-panel.close"), Exact = true }).ClickAsync();

        await CaptureLinkPanelsAsync(page, texts, camera);

        await OpenAsync(page, "#/shared", Heading(page, texts.T("shared.title")));
        await camera.CaptureAsync(page, "shared",
        [
            Table(page, texts.T("shared.with-you-title")),
            Button(page, texts.T("shared.manage-label", ("name", FamilySeeder.Holidays))),
            page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = texts.T("shared.links-open"), Exact = true }),
        ]);

        await CaptureLinksPageAsync(page, texts, camera);
    }

    private async Task CaptureLinksPageAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        var links = Table(page, texts.T("public-links.title"));
        await OpenAsync(page, "#/links", links);
        var expired = Row(links, FamilySeeder.InsuranceFile);
        await camera.CaptureAsync(page, "links-page",
        [
            SideBar(page, texts).GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = texts.T("app.nav.links"), Exact = true }),
            Picker(page, texts.T("public-links.show")),
            page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = texts.T("public-links.open-folder", ("name", FamilySeeder.Photos)), Exact = true }),
            Row(links, FamilySeeder.Party).GetByRole(AriaRole.Cell).Nth(1),
            Row(links, FamilySeeder.Photos).GetByRole(AriaRole.Cell).Nth(3),
            expired.GetByRole(AriaRole.Cell).Nth(6),
            Button(page, texts.T("public-links.extend-label", ("name", FamilySeeder.Photos))),
            Button(page, texts.T("public-links.delete-label", ("name", FamilySeeder.Photos))),
        ]);
    }

    private static async Task CaptureLinkPanelsAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await Button(page, texts.T("entry.link-label", ("name", FamilySeeder.Photos))).ClickAsync();
        var panel = Region(page, texts.T("link-panel.label"));
        await camera.CaptureAsync(page, "link-panel",
        [
            panel.GetByRole(AriaRole.Group, new LocatorGetByRoleOptions { Name = texts.T("link-panel.kind") }),
            Field(page, texts.T("link-panel.expires-in")), Field(page, texts.T("link-panel.password")), Field(page, texts.T("link-panel.download-limit")),
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("link-panel.create"), Exact = true }),
            panel.Locator("ul.links > li").First,
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("link-panel.close"), Exact = true }),
        ]);
        await panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("link-panel.close"), Exact = true }).ClickAsync();

        await Button(page, texts.T("entry.link-label", ("name", FamilySeeder.Party))).ClickAsync();
        await Field(page, texts.T("link-panel.kind-drop")).CheckAsync();
        await camera.CaptureAsync(page, "drop-link-panel",
        [
            Field(page, texts.T("link-panel.kind-drop")), Field(page, texts.T("link-panel.expires-in")), Field(page, texts.T("link-panel.password")),
            Field(page, texts.T("link-panel.drop-limit")),
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("link-panel.create"), Exact = true }),
            panel.Locator("ul.links > li").First,
        ]);
        await panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("link-panel.close"), Exact = true }).ClickAsync();
    }

    private async Task CapturePersonalScreensAsync(Family family, ScreenTexts texts, ScreenCamera camera)
    {
        var page = family.Claire;
        var trash = Table(page, texts.T("trash.title"));
        await OpenAsync(page, "#/trash", trash);
        await camera.CaptureAsync(page, "trash",
        [
            Button(page, texts.T("trash.empty")), page.GetByText(texts.T("trash.intro.other", ("count", "30"))),
            page.GetByRole(AriaRole.Searchbox, new PageGetByRoleOptions { Name = texts.T("trash.filter"), Exact = true }),
            Button(page, texts.T("trash.restore-label", ("name", "Ancien devis.pdf"))), Button(page, texts.T("trash.delete-label", ("name", "Ancien devis.pdf"))),
            Row(trash, "Ancien devis.pdf").Locator("span.expiry"),
        ]);

        await OpenAsync(page, "#/", Table(page, texts.T("files.table")));
        var search = page.GetByRole(AriaRole.Searchbox, new PageGetByRoleOptions { Name = texts.T("search.label") });
        await search.FillAsync("photo");
        await search.PressAsync("Enter");
        var results = Table(page, texts.T("search.results"));
        await Expect(results).ToBeVisibleAsync();
        await camera.CaptureAsync(page, "search",
            [search, page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Status), results.GetByRole(AriaRole.Link).First, results.Locator("tbody tr td.detail").First]);

        await CaptureActivityAsync(family, texts, camera);
        await CaptureChatAsync(page, texts, camera);

        await OpenAsync(page, "#/account", Heading(page, texts.T("account.title")));
        await camera.CaptureAsync(page, "account",
        [
            page.Locator("label.language"), page.GetByText(texts.T("account.storage")),
            Heading(page, texts.T("notifications.title")), Heading(page, texts.T("presence.title")), Heading(page, texts.T("password.title")),
            Button(page, texts.T("password.sign-out-everywhere")), Heading(page, texts.T("passkeys.title")),
            Heading(page, texts.T("authenticator.title")), Heading(page, texts.T("app-passwords.title")),
            Heading(page, texts.T("api-tokens.title")),
        ], fullPage: true);
    }

    // Opening the feed marks it read, so each language first gets a new entry: Paul adds a photo to the shared folder.
    private async Task CaptureActivityAsync(Family family, ScreenTexts texts, ScreenCamera camera)
    {
        var page = family.Claire;
        var holidays = await (await SharedPage.OpenAsync(family.Paul, fixture.BaseAddress)).OpenIncomingAsync(FamilySeeder.Holidays);
        await holidays.UploadAsync(texts.IsFrench ? "Lac.jpg" : "Pique-nique.jpg", FamilySeeder.Photo(texts.Language.Length + 50));
        await page.GotoAsync(new Uri(fixture.BaseAddress, "#/").ToString());
        await page.ReloadAsync();
        var activity = SideBar(page, texts).GetByRole(AriaRole.Link).Filter(new LocatorFilterOptions { HasText = texts.T("app.nav.activity") });
        await Expect(page.GetByTestId("activity-unread")).ToBeVisibleAsync();
        await activity.ClickAsync();
        var feed = page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = texts.T("activity.title") });
        await camera.CaptureAsync(page, "activity",
            [activity, feed.GetByRole(AriaRole.Listitem).First.Locator("span.sentence"), feed.Locator("time").First]);
    }

    // The group conversation with its members and the notice of Léa's arrival, beside the list of people a new
    // conversation offers, with their presence.
    private async Task CaptureChatAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await OpenAsync(page, "#/chat", Heading(page, texts.T("chat.title")));
        var conversations = page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = texts.T("chat.conversations") });
        await conversations.GetByRole(AriaRole.Link).Filter(new LocatorFilterOptions { HasText = FamilySeeder.GroupConversation }).ClickAsync();
        var messages = page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = texts.T("chat.messages") });
        await Expect(messages.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(4);
        await Button(page, texts.T("chat.new")).ClickAsync();
        var picker = page.GetByRole(AriaRole.Form, new PageGetByRoleOptions { Name = texts.T("chat.new") });
        await Expect(picker.GetByText(texts.T("chat.presence.online")).First).ToBeVisibleAsync();
        var members = page.GetByRole(AriaRole.List, new PageGetByRoleOptions { Name = texts.T("chat.members") });
        await camera.CaptureAsync(page, "chat",
        [
            Button(page, texts.T("chat.new")), picker.GetByRole(AriaRole.Group).First,
            conversations.GetByRole(AriaRole.Link).Filter(new LocatorFilterOptions { HasText = FamilySeeder.GroupConversation }),
            members, Button(page, texts.T("chat.invite")), Button(page, texts.T("chat.hide")), Button(page, texts.T("chat.leave")),
            messages.Locator("li.notice"), page.GetByRole(AriaRole.Textbox, new PageGetByRoleOptions { Name = texts.T("chat.message") }),
            Button(page, texts.T("chat.send")),
        ]);
    }

    private async Task CapturePhoneScreensAsync(Family family, ScreenTexts texts, ScreenCamera camera)
    {
        await using var context = await fixture.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            Locale = Locale(texts),
            ColorScheme = ColorScheme.Light,
            UserAgent = IphoneAgent,
            IsMobile = true,
            HasTouch = true,
            ViewportSize = new ViewportSize { Width = 390, Height = 844 },
        });
        var page = await context.NewPageAsync();
        await SignInAsync(page, texts, "claire", family.ClairePassword);

        await OpenAsync(page, "#/", Table(page, texts.T("files.table")));
        var drawerButton = page.GetByRole(AriaRole.Banner).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("app.nav.open"), Exact = true });
        await camera.CaptureAsync(page, "phone-files",
        [
            drawerButton,
            page.GetByRole(AriaRole.Banner).Locator("a.bell"),
            page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("files.new"), Exact = true }),
            Table(page, texts.T("files.table")),
        ]);

        await drawerButton.ClickAsync();
        var drawer = page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = texts.T("app.nav.menu"), Exact = true });
        await Expect(drawer).ToBeVisibleAsync();
        await camera.CaptureAsync(page, "phone-menu",
        [
            drawer.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("app.nav.close"), Exact = true }),
            SideBar(page, texts),
            page.GetByTestId("storage-gauge"),
        ]);
        await page.Keyboard.PressAsync("Escape");
        await Expect(drawer).ToHaveCountAsync(0);

        // On a phone each link is a card: the cells are found by their place, since a table shown as blocks may lose its roles.
        await OpenAsync(page, "#/links", Heading(page, texts.T("public-links.title")));
        var card = page.Locator("table.links tr[data-state]").Filter(new LocatorFilterOptions { HasText = FamilySeeder.Photos });
        await camera.CaptureAsync(page, "phone-links",
        [
            card.Locator("td.target"),
            card.Locator("td.expiry"),
            Button(page, texts.T("public-links.extend-label", ("name", FamilySeeder.Photos))),
        ]);

        await OpenAsync(page, "#/account", Heading(page, texts.T("account.title")));
        var install = page.GetByTestId("install-app");
        await install.ScrollIntoViewIfNeededAsync();
        await camera.CaptureAsync(page, "phone-account", [install]);
    }

    private async Task CaptureAdministrationScreensAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await OpenTabAsync(page, texts, "admin.tab.users");
        var users = Table(page, texts.T("users.title"));
        await Expect(Table(page, texts.T("deleted-accounts.title"))).ToBeVisibleAsync();
        await camera.CaptureAsync(page, "admin-users",
        [
            page.GetByRole(AriaRole.Tablist), Field(page, texts.T("users.user-name")), Button(page, texts.T("users.create")),
            page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = texts.T("users.new-service-title"), Exact = true }), users,
            Button(page, texts.T("users.open", ("name", "claire"))), Table(page, texts.T("deleted-accounts.title")),
        ], fullPage: true);

        // The panel is as high as the window and scrolls. A taller window shows it whole in one picture.
        await page.SetViewportSizeAsync(FamilySeeder.Desktop.Width, 1320);
        await Button(page, texts.T("users.open", ("name", "claire"))).ClickAsync();
        var panel = page.GetByRole(AriaRole.Dialog);
        await camera.CaptureAsync(page, "user-details",
        [
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("users.grant-admin"), Exact = true }),
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("users.reset-link"), Exact = true }),
            panel.GetByLabel(texts.T("users.storage-limit"), new LocatorGetByLabelOptions { Exact = true }),
            panel.GetByLabel(texts.T("users.request-limit"), new LocatorGetByLabelOptions { Exact = true }),
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("users.save-limits"), Exact = true }),
            panel.GetByRole(AriaRole.Heading, new LocatorGetByRoleOptions { Name = texts.T("users.section.security"), Exact = true }),
            panel.GetByRole(AriaRole.Heading, new LocatorGetByRoleOptions { Name = texts.T("users.section.api-tokens"), Exact = true }),
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("users.disable"), Exact = true }),
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("users.delete"), Exact = true }),
            panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("users.close-panel"), Exact = true }),
        ]);
        await panel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("users.close-panel"), Exact = true }).ClickAsync();
        await page.SetViewportSizeAsync(FamilySeeder.Desktop.Width, FamilySeeder.Desktop.Height);

        await CaptureGroupsAsync(page, texts, camera);
        await CaptureServerTabsAsync(page, texts, camera);
    }

    private async Task OpenTabAsync(IPage page, ScreenTexts texts, string tab)
    {
        await OpenAsync(page, "#/admin", page.GetByRole(AriaRole.Tablist));
        await page.GetByRole(AriaRole.Tab, new PageGetByRoleOptions { Name = texts.T(tab), Exact = true }).ClickAsync();
    }

    private async Task CaptureGroupsAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await OpenTabAsync(page, texts, "admin.tab.groups");
        var group = Region(page, texts.T("groups.group-label", ("name", FamilySeeder.Group)));
        await camera.CaptureAsync(page, "groups",
        [
            Field(page, texts.T("groups.name")), Button(page, texts.T("groups.create")), group.Locator("h3"),
            group.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("groups.rename"), Exact = true }),
            group.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("groups.delete"), Exact = true }),
            group.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("groups.remove"), Exact = true }).First,
            group.GetByLabel(texts.T("groups.add-member")),
            group.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("groups.add"), Exact = true }),
        ]);
    }

    private async Task CaptureServerTabsAsync(IPage page, ScreenTexts texts, ScreenCamera camera)
    {
        await OpenTabAsync(page, texts, "admin.tab.storage");
        await camera.CaptureAsync(page, "storage",
        [
            Field(page, texts.T("storage.location-name")), Field(page, texts.T("storage.folder-on-server")), Button(page, texts.T("storage.add")),
            Heading(page, texts.T("storage.locations-title")), Button(page, texts.T("storage.make-default")),
            page.GetByRole(AriaRole.Combobox, new PageGetByRoleOptions { Name = texts.T("storage.user"), Exact = true }),
            Picker(page, texts.T("storage.move-to")), Button(page, texts.T("storage.move-files")), Heading(page, texts.T("storage.moves-title")),
        ], fullPage: true);

        await OpenTabAsync(page, texts, "admin.tab.blocked");
        var blocked = page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = "203.0.113.0/24" });
        var banned = page.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = FamilySeeder.BannedAddress });
        await camera.CaptureAsync(page, "blocked-networks",
        [
            Field(page, texts.T("block-list.network")), Field(page, texts.T("block-list.reason")), Picker(page, texts.T("block-list.duration")),
            Button(page, texts.T("block-list.block")), blocked, blocked.GetByRole(AriaRole.Button), banned.Locator(".automatic"),
        ]);

        await OpenTabAsync(page, texts, "admin.tab.allowed");
        var signedIn = page.Locator("section[data-list='signed-in-area']");
        var home = signedIn.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = FamilySeeder.HomeNetwork });
        await camera.CaptureAsync(page, "allowed-networks",
        [
            page.GetByText(texts.T("allowed-networks.your-address").Split('{')[0].Trim()),
            page.Locator("section[data-list='administration']").Locator("h3"), signedIn.Locator("h3"), home,
            home.GetByRole(AriaRole.Button), signedIn.GetByLabel(texts.T("allowed-networks.network")),
            signedIn.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("allowed-networks.add"), Exact = true }),
            signedIn.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = texts.T("allowed-networks.add-mine"), Exact = true }),
        ], fullPage: true);

        await OpenTabAsync(page, texts, "admin.tab.settings");
        var filter = page.GetByRole(AriaRole.Main).GetByRole(AriaRole.Searchbox);
        await filter.FillAsync("RetentionDays");
        var setting = page.Locator("tr[data-key='Tidhold:Trash:RetentionDays']");
        await camera.CaptureAsync(page, "settings", [filter, setting.Locator("th"), setting.Locator("td").First, setting.Locator("div.actions")]);

        await OpenTabAsync(page, texts, "admin.tab.diagnostics");
        await camera.CaptureAsync(page, "diagnostics",
        [
            page.Locator("dl.facts"), Table(page, texts.T("diagnostics.checks")),
            page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = texts.T("diagnostics.download-report") }),
            Button(page, texts.T("diagnostics.refresh")), Heading(page, texts.T("diagnostics.notifications")),
        ], fullPage: true);
    }
}
