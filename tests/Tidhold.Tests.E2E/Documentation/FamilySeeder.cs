using System.Text;
using Microsoft.Playwright;
using NetVips;
using Tidhold.Tests.E2E.Pages;
using static Microsoft.Playwright.Assertions;

namespace Tidhold.Tests.E2E.Documentation;

/// <summary>The accounts and pages of the family the documentation shows, and the links made while filling it.</summary>
internal sealed record Family(IPage Administrator, IPage Claire, IPage Paul, string ClairePassword, string ReadLink, string DropLink);

/// <summary>
/// Fills a fresh instance with the files of a family, through the interface as a person would: folders, photos, a shared
/// folder each way, public links, a file sent through a drop link, a trash, versions, a chat and the administration lists.
/// Everything is done in English, before the screens are captured in each language.
/// </summary>
internal sealed class FamilySeeder(TidholdE2EFixture fixture)
{
    public const string Photos = "Photos 2026";
    public const string Papers = "Papiers";
    public const string Holidays = "Vacances";
    public const string Party = "Photos de la fête";
    public const string ShoppingList = "Liste de courses.txt";
    public const string InsuranceFile = "Assurance habitation.pdf";
    public const string Group = "Famille Martin";
    public const string Music = "Musique";
    public const string GroupConversation = "Vacances d'été";
    public const string BannedAddress = "198.51.100.23";
    public const string HomeNetwork = "192.168.68.0/24";

    /// <summary>The songs of the holidays, with their length in seconds: a few minutes each, as real songs.</summary>
    public static readonly (string Name, int Seconds)[] Songs = [("Route des vacances.wav", 154), ("Feu de camp.wav", 187), ("Soirée sur la plage.wav", 203)];

    private static readonly string[] PhotoNames = ["Plage.jpg", "Montagne.jpg", "Coucher de soleil.jpg", "Anniversaire de Léa.jpg", "Jardin.jpg", "Marché.jpg"];

    public static ViewportSize Desktop { get; } = new() { Width = 1280, Height = 800 };

    /// <summary>A storage location of the test machine, deleted when the documentation is written.</summary>
    public LocalFolder ExternalDisk { get; } = new("tidhold-doc-usb-");

    public async Task<Family> SeedAsync()
    {
        var administrator = await fixture.GetAdministratorPageAsync();
        await administrator.SetViewportSizeAsync(Desktop.Width, Desktop.Height);

        var clairePassword = $"Claire-{Guid.NewGuid():N}";
        var claire = await SignInAsync("claire", "Claire Martin", clairePassword);
        var paul = await SignInAsync("paul", "Paul Martin", $"Paul-{Guid.NewGuid():N}");
        await FillAdministrationAsync(administrator);

        await FillHomeAsync(claire);
        await ShareBothWaysAsync(claire, paul);
        var (readLink, dropLink) = await MakeLinksAsync(claire);
        await SendThroughDropLinkAsync(dropLink);
        await ChatAsync(claire, paul);
        await (await AccountPage.OpenAsync(claire, fixture.BaseAddress)).CreateAppPasswordAsync("Téléphone de Claire", clairePassword);

        return new Family(administrator, claire, paul, clairePassword, readLink, dropLink);
    }

    /// <summary>A new browser context in the light theme and the size of the screenshots.</summary>
    public Task<IBrowserContext> NewContextAsync(string locale) =>
        fixture.Browser.NewContextAsync(new BrowserNewContextOptions { Locale = locale, ColorScheme = ColorScheme.Light, ViewportSize = Desktop });

    /// <summary>A photo-like picture: a sky to sea gradient with a sun, in colours that change with <paramref name="seed"/>.</summary>
    public static byte[] Photo(int seed, int width = 640, int height = 427)
    {
        var random = new Random(seed);
        double[] sky = [random.Next(60, 140), random.Next(120, 200), random.Next(200, 255)];
        double[] sea = [random.Next(10, 60), random.Next(60, 120), random.Next(90, 160)];
        using var coordinates = Image.Xyz(width, height);
        using var down = coordinates[1] / height;
        using var up = 1 - down;
        using var red = (up * sky[0]) + (down * sea[0]);
        using var green = (up * sky[1]) + (down * sea[1]);
        using var blue = (up * sky[2]) + (down * sea[2]);
        using var picture = red.Bandjoin(green, blue);
        using var dx = coordinates[0] - (width * random.Next(25, 75) / 100.0);
        using var dy = coordinates[1] - (height * 0.35);
        using var sun = ((dx * dx) + (dy * dy)) < (height * height / 64.0);
        using var withSun = sun.Ifthenelse(new double[] { 250, 214, 120 }, picture);
        using var srgb = withSun.Cast(Enums.BandFormat.Uchar).Copy(interpretation: Enums.Interpretation.Srgb);
        return srgb.WriteToBuffer(".jpg[Q=82]");
    }

    private async Task<IPage> SignInAsync(string userName, string displayName, string password)
    {
        var context = await NewContextAsync("en-US");
        var page = await context.NewPageAsync();
        await fixture.InviteAndChoosePasswordAsync(page, userName, displayName, password);
        await (await SignInPage.OpenAsync(page, fixture.BaseAddress)).SignInWithPasswordAsync(userName, password);
        await Expect(TidholdE2EFixture.SignedInAs(page, displayName)).ToBeVisibleAsync();
        return page;
    }

    private async Task FillAdministrationAsync(IPage page)
    {
        var users = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Users");
        await users.InviteAsync("lea", "Léa Martin");
        await users.InviteAsync("marc", "Marc Durand");
        await users.DeleteUserAsync("marc");
        await users.OpenUserAsync("claire");
        await users.SetLimitsAsync("50", "GB", string.Empty);
        await Expect(users.UserPanel.GetByRole(AriaRole.Status)).ToHaveTextAsync("Limits saved");
        await users.CloseUserAsync();

        var groups = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Groups");
        await groups.CreateGroupAsync(Group);
        await groups.AddMemberAsync(Group, "Claire Martin (claire)");
        await Expect(groups.Group(Group).GetByRole(AriaRole.Listitem)).ToContainTextAsync("Claire Martin");
        await groups.AddMemberAsync(Group, "Paul Martin (paul)");
        await Expect(groups.Group(Group).GetByRole(AriaRole.Listitem)).ToHaveCountAsync(2);

        var storage = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Storage");
        await storage.AddLocationAsync("Disque USB", ExternalDisk.Path);

        var blocked = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Blocked networks");
        await page.GetByLabel("Duration").SelectOptionAsync(new SelectOptionValue { Label = "7 days" });
        await blocked.BlockAsync("203.0.113.0/24", "Scanner");
        await Expect(blocked.BlockedNetwork("203.0.113.0/24")).ToBeVisibleAsync();
        await fixture.BanAutomaticallyAsync(BannedAddress, lockouts: 3);

        // The ban tells every administrator in the activity feed. Opening the feed marks it read, so that its badge does not
        // show in the administration screens.
        await page.GotoAsync(new Uri(fixture.BaseAddress, "#/activity").ToString());
        await Expect(page.GetByTestId("activity-unread")).ToHaveCountAsync(0);

        var allowed = await AdministrationPage.OpenAsync(page, fixture.BaseAddress, "Allowed networks");
        await allowed.AllowMyAddressAsync("signed-in-area");
        await allowed.ConfirmWithPasskeyAsync(fixture.AdministratorPassword);
        // The list is drawn again once the address is saved, which empties its field. Typing before that loses the text
        // on a busy machine.
        await Expect(allowed.AllowedNetwork("signed-in-area", "127.0.0.1/32")).ToBeVisibleAsync();
        await allowed.AllowNetworkAsync("signed-in-area", HomeNetwork);
        await Expect(allowed.AllowedNetwork("signed-in-area", HomeNetwork)).ToBeVisibleAsync();
    }

    private async Task FillHomeAsync(IPage page)
    {
        // Deleted first, so that the trash lists it last, under the files its screen page describes (ADR 0048).
        var calendars = await CalendarsPage.OpenAsync(page, fixture.BaseAddress);
        await calendars.CreateCollectionAsync("Address book", "Anciens voisins");
        await calendars.DeleteCollectionAsync("Anciens voisins");

        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        foreach (var folder in new[] { Photos, Papers, Holidays, Party, "Brouillons" })
        {
            await files.CreateFolderAsync(folder);
        }

        await files.UploadAsync("Budget familial.ods", Encoding.UTF8.GetBytes("Budget"));
        await files.UploadAsync("Ancien devis.pdf", Encoding.ASCII.GetBytes("%PDF-1.4 devis"));
        await files.DeleteAsync("Ancien devis.pdf");
        await files.DeleteAsync("Brouillons");
        await Expect(files.FileLink("Ancien devis.pdf")).ToHaveCountAsync(0);

        await files.OpenFolderAsync(Photos);
        for (var index = 0; index < PhotoNames.Length; index++)
        {
            await files.UploadAsync(PhotoNames[index], Photo(index + 1));
        }

        await files.UploadAsync("Flou.jpg", Photo(40));
        await files.DeleteAsync("Flou.jpg");

        files = await FilesPage.OpenAsync(page, fixture.BaseAddress, Holidays);
        await files.CreateFolderAsync(Music);
        await files.OpenFolderAsync(Music);
        for (var index = 0; index < Songs.Length; index++)
        {
            await files.UploadAsync(Songs[index].Name, Tone.Wav(Songs[index].Seconds, frequency: 330 + (110 * index)));
        }

        files = await FilesPage.OpenAsync(page, fixture.BaseAddress, Papers);
        await files.UploadAsync(InsuranceFile, Encoding.ASCII.GetBytes("%PDF-1.4 assurance"));
        await files.UploadAsync("Impôts 2025.pdf", Encoding.ASCII.GetBytes("%PDF-1.4 impots"));
        await files.UploadAsync(ShoppingList, Encoding.UTF8.GetBytes("Pain\nLait\n"));
        await ReplaceAsync(files, ShoppingList, "Pain\nLait\nPommes\n");
        await ReplaceAsync(files, ShoppingList, "Pain\nLait\nPommes\nCafé\nFromage\n");
        await files.ClearFinishedUploadsAsync();
    }

    // Sending a file under a name that is taken, then choosing Replace, keeps the earlier content as a version.
    private static async Task ReplaceAsync(FilesPage files, string name, string content)
    {
        var bytes = Encoding.UTF8.GetBytes(content);
        await files.ChooseFilesAsync(new FilePayload { Name = name, MimeType = "text/plain", Buffer = bytes });
        await files.Uploads.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = $"Replace {name}", Exact = true }).ClickAsync();
        await Expect(files.Table.GetByRole(AriaRole.Row).Filter(new LocatorFilterOptions { HasText = name })).ToContainTextAsync($"{bytes.Length} B");
    }

    private async Task ShareBothWaysAsync(IPage claire, IPage paul)
    {
        var files = await FilesPage.OpenAsync(claire, fixture.BaseAddress);
        await GiveAccessAsync(files, Holidays, "paul", "Paul Martin", "Can edit");
        await files.SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close" }).ClickAsync();
        await GiveAccessAsync(files, Photos, "Famille", $"{Group} (group)", "Can view");
        await files.SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close" }).ClickAsync();

        var paulFiles = await FilesPage.OpenAsync(paul, fixture.BaseAddress);
        await paulFiles.CreateFolderAsync("Recettes");
        await paulFiles.OpenFolderAsync("Recettes");
        await paulFiles.UploadAsync("Tarte aux pommes.txt", Encoding.UTF8.GetBytes("Pommes, farine, beurre"));
        paulFiles = await FilesPage.OpenAsync(paul, fixture.BaseAddress);
        await GiveAccessAsync(paulFiles, "Recettes", "claire", "Claire Martin", "Can view");

        var holidays = await (await SharedPage.OpenAsync(paul, fixture.BaseAddress)).OpenIncomingAsync(Holidays);
        await holidays.UploadAsync("Camping.jpg", Photo(21));
        await holidays.UploadAsync("Randonnée.jpg", Photo(22));
        await holidays.ClearFinishedUploadsAsync();
    }

    private static async Task GiveAccessAsync(FilesPage files, string folder, string search, string option, string right)
    {
        await files.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = $"Share {folder}", Exact = true }).ClickAsync();
        await files.SharePanel.GetByLabel("Find a person or a group").FillAsync(search);
        await files.SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Search" }).ClickAsync();
        await files.SharePanel.GetByLabel("Give access to").SelectOptionAsync(new SelectOptionValue { Label = option });
        await files.SharePanel.GetByLabel("Right to give").SelectOptionAsync(new SelectOptionValue { Label = right });
        await files.SharePanel.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Give access" }).ClickAsync();
        await Expect(files.SharePanel.GetByRole(AriaRole.Cell, new LocatorGetByRoleOptions { Name = option, Exact = true })).ToBeVisibleAsync();
    }

    private async Task<(string Read, string Drop)> MakeLinksAsync(IPage page)
    {
        var files = await FilesPage.OpenAsync(page, fixture.BaseAddress);
        var read = await files.CreateLinkAsync(Photos);
        await page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Public link" }).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close" }).ClickAsync();
        var drop = await files.CreateLinkAsync(Party, password: null, drop: true);
        await page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Public link" }).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close" }).ClickAsync();

        // Made last and expired by hand: making a link removes the expired links of its owner.
        var papers = await FilesPage.OpenAsync(page, fixture.BaseAddress, Papers);
        await papers.CreateLinkAsync(InsuranceFile, password: "Assurance-2026");
        await page.GetByRole(AriaRole.Region, new PageGetByRoleOptions { Name = "Public link" }).GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close" }).ClickAsync();
        await fixture.ExpireLinksAsync($"{Papers}/{InsuranceFile}", TimeSpan.FromDays(3));
        return (read, drop);
    }

    private async Task SendThroughDropLinkAsync(string link)
    {
        await using var context = await NewContextAsync("en-US");
        var page = await context.NewPageAsync();
        await page.GotoAsync(link);
        await new PublicLinkPage(page).SendAsync(("Photo de Julie.jpg", Photo(30)));
        await Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Level = 1 })).ToHaveTextAsync("Thank you");
    }

    private async Task ChatAsync(IPage claire, IPage paul)
    {
        var chat = await ChatPage.OpenAsync(claire, fixture.BaseAddress);
        await chat.StartWithAsync(["Paul Martin"]);
        await chat.SendAsync("Les photos de la plage sont dans Vacances.");

        var reply = await ChatPage.OpenAsync(paul, fixture.BaseAddress);
        await reply.OpenConversationAsync("Claire Martin");
        await reply.SendAsync("Merci ! J'ajoute les miennes ce soir.");
        await chat.SendAsync("Pense aussi au devis de l'assurance, il est dans Papiers.");
        await Expect(chat.Messages.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(3);

        // A group conversation that Léa joins later, so that the screen shows its members and the notice of her arrival.
        await chat.StartWithAsync(["Paul Martin"], GroupConversation);
        await chat.SendAsync("On part le 12 juillet ? Je réserve la location cette semaine.");
        await reply.OpenConversationAsync(GroupConversation);
        await reply.SendAsync("Le 12 me va. J'invite Léa, elle voulait venir.");
        await reply.InviteAsync("Léa Martin");
        await chat.SendAsync("Parfait, je lui envoie les photos de la maison.");
        await Expect(chat.Messages.GetByRole(AriaRole.Listitem)).ToHaveCountAsync(4);
    }
}
