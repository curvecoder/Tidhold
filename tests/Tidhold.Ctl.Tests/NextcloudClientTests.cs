using System.Text;
using AwesomeAssertions;
using Tidhold.Ctl.Nextcloud;

namespace Tidhold.Ctl.Tests;

/// <summary>What tidholdctl reads from Nextcloud with the app password of one account (ADR 0052).</summary>
public sealed class NextcloudClientTests
{
    private static readonly DateTimeOffset Modified = new(2024, 5, 17, 8, 30, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetAccountAsync_WhenSignedIn_ReadsTheIdTheDisplayNameAndTheEmail()
    {
        using var nextcloud = new FakeNextcloud();
        using var http = new HttpClient(nextcloud);

        var account = await Client(http).GetAccountAsync(Token);

        account.Should().Be(new NextcloudAccount("ana", "Ana Martin", "ana@example.org"));
    }

    [Fact]
    public async Task GetAccountAsync_WhenThePasswordIsWrong_SaysToUseAnAppPassword()
    {
        using var nextcloud = new FakeNextcloud();
        using var http = new HttpClient(nextcloud);

        var reading = () => Client(http, password: "wrong").GetAccountAsync(Token);

        (await reading.Should().ThrowAsync<NextcloudException>()).Which.Message.Should().Contain("app password");
    }

    [Fact]
    public async Task ListCollectionsAsync_WhenSomeAreSharedOrMadeByNextcloud_KeepsThoseTheAccountOwns()
    {
        using var nextcloud = new FakeNextcloud();
        nextcloud.Calendars["personal"] = ("Personal", "#0082C9", "principals/users/ana/", "BEGIN:VCALENDAR");
        nextcloud.Calendars["family_shared_by_ben"] = ("Family", "#FF0000", "principals/users/ben/", "BEGIN:VCALENDAR");
        nextcloud.Calendars["contact_birthdays"] = ("Contact birthdays", "#FFFFCA", "principals/users/ana/", "BEGIN:VCALENDAR");
        nextcloud.AddressBooks["contacts"] = ("Contacts", "principals/users/ana/", "BEGIN:VCARD");
        nextcloud.AddressBooks["z-server-generated--system"] = ("Accounts", "principals/system/system/", "BEGIN:VCARD");
        using var http = new HttpClient(nextcloud);

        var collections = await Client(http).ListCollectionsAsync("ana", Token);

        collections.Select(collection => (collection.Kind, collection.Name, collection.Color)).Should().BeEquivalentTo(
            [(NextcloudCollectionKind.Calendar, "Personal", "#0082C9"), (NextcloudCollectionKind.AddressBook, "Contacts", string.Empty)]);
    }

    [Fact]
    public async Task ExportAsync_WhenTheExportFitsTheLimit_ReadsItAndOtherwiseReturnsNothing()
    {
        using var nextcloud = new FakeNextcloud();
        nextcloud.Calendars["personal"] = ("Personal", "#0082C9", "principals/users/ana/", "BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n");
        using var http = new HttpClient(nextcloud);
        var client = Client(http);
        var calendar = (await client.ListCollectionsAsync("ana", Token)).Single();

        var export = await client.ExportAsync(calendar, maximumBytes: 1024, Token);
        var tooLarge = await client.ExportAsync(calendar, maximumBytes: 10, Token);

        Encoding.UTF8.GetString(export ?? []).Should().Be("BEGIN:VCALENDAR\r\nEND:VCALENDAR\r\n");
        tooLarge.Should().BeNull();
    }

    [Fact]
    public async Task ListFolderAsync_WhenTheXmlDeclarationHoldsInvalidBytes_SaysNextcloudAnsweredSomethingElse()
    {
        // These bytes make .NET's XML reader throw ArgumentOutOfRangeException (found by AFL++, fuzz/findings/dav-xml).
        var answer = Convert.FromHexString("3C3F786D6C2076657273696F6E3D22312E308B8B8B8B8B8B8BCECECECECECECECECECECECECECECECECECECECECECECECECECECECECECE8B8B8B223F3E3C446F6E3D22312E306E733A443D22726E3A78223E3C443E3C444E70726F703E3C5A3A6F723E41");
        using var nextcloud = new FakeNextcloud { PropFindAnswer = answer };
        using var http = new HttpClient(nextcloud);

        var listing = () => Client(http).ListFolderAsync("ana", string.Empty, Token);

        (await listing.Should().ThrowAsync<NextcloudException>()).Which.Message.Should().Contain("other than WebDAV");
    }

    [Fact]
    public async Task ListFolderAsync_WhenNamesAreEscaped_ReadsThemDecodedWithTheirSizesAndDates()
    {
        using var nextcloud = new FakeNextcloud();
        nextcloud.AddFile("Photos d'été/plage #1.jpg", "jpeg", Modified);
        nextcloud.AddFile("notes.txt", "hello", Modified);
        using var http = new HttpClient(nextcloud);
        var client = Client(http);

        var root = await client.ListFolderAsync("ana", string.Empty, Token);
        var photos = await client.ListFolderAsync("ana", "Photos d'été", Token);

        root.Should().BeEquivalentTo([
            new NextcloudEntry("Photos d'été", IsFolder: true, 0, DateTimeOffset.UnixEpoch, IsShared: false),
            new NextcloudEntry("notes.txt", IsFolder: false, 5, Modified, IsShared: false),
        ]);
        photos.Should().ContainSingle().Which.Name.Should().Be("plage #1.jpg");
    }

    [Fact]
    public async Task ListFolderAsync_WhenAnEntryIsSharedWithTheAccountOrMounted_MarksIt()
    {
        using var nextcloud = new FakeNextcloud();
        nextcloud.AddFile("from-ben.pdf", "pdf", Modified, permissions: "SRGDNVW");
        nextcloud.AddFile("Group folder/plan.odt", "odt", Modified);
        nextcloud.Folders["Group folder"] = "RMGDNVCK";
        using var http = new HttpClient(nextcloud);

        var root = await Client(http).ListFolderAsync("ana", string.Empty, Token);

        root.Should().OnlyContain(entry => entry.IsShared);
    }

    [Fact]
    public async Task ListFolderAsync_WhenNextcloudIsServedBelowAFolder_ReadsItsEntries()
    {
        using var nextcloud = new FakeNextcloud { Root = "/nextcloud/" };
        nextcloud.AddFile("notes.txt", "hello", Modified);
        using var http = new HttpClient(nextcloud);

        var root = await Client(http, address: "https://cloud.example.org/nextcloud").ListFolderAsync("ana", string.Empty, Token);

        root.Should().ContainSingle().Which.Name.Should().Be("notes.txt");
    }

    [Fact]
    public async Task CopyFileAsync_WhenTheFileExists_WritesItsContent()
    {
        using var nextcloud = new FakeNextcloud();
        nextcloud.AddFile("Docs/a b.txt", "hello", Modified);
        using var http = new HttpClient(nextcloud);
        using var copy = new MemoryStream();

        await Client(http).CopyFileAsync("ana", "Docs/a b.txt", copy, maximumBytes: 5, Token);

        Encoding.UTF8.GetString(copy.ToArray()).Should().Be("hello");
    }

    [Fact]
    public async Task CopyFileAsync_WhenNextcloudRefusesIt_SaysWhichFile()
    {
        using var nextcloud = new FakeNextcloud();
        using var http = new HttpClient(nextcloud);
        using var copy = new MemoryStream();

        var copying = () => Client(http).CopyFileAsync("ana", "gone.txt", copy, maximumBytes: 5, Token);

        (await copying.Should().ThrowAsync<NextcloudException>()).Which.Message.Should().Contain("gone.txt").And.Contain("404");
    }

    [Fact]
    public async Task ListCollectionsAsync_WhenACollectionIsOnAnotherServer_LeavesItOutAndNeverCallsIt()
    {
        using var nextcloud = new FakeNextcloud();
        nextcloud.ExtraCalendarHrefs.Add("http://10.0.0.5:8080/remote.php/dav/calendars/ana/elsewhere/");
        nextcloud.ExtraCalendarHrefs.Add("https://cloud.example.org/index.php/apps/elsewhere/");
        using var http = new HttpClient(nextcloud);

        var collections = await Client(http).ListCollectionsAsync("ana", Token);

        collections.Should().NotContain(collection => collection.Name == "Elsewhere");
    }

    [Fact]
    public async Task ListFolderAsync_WhenTheAnswerIsLargerThanTheLimit_SaysWhichSettingToRaise()
    {
        using var nextcloud = new FakeNextcloud();
        for (var index = 0; index < 20; index++)
        {
            nextcloud.AddFile($"file-{index}.txt", "x", Modified);
        }

        using var http = new HttpClient(nextcloud);

        var listing = () => Client(http, maximumListingBytes: 1000).ListFolderAsync("ana", string.Empty, Token);

        (await listing.Should().ThrowAsync<NextcloudException>()).Which.Message.Should().Contain("Tidhold:Migration:MaximumListingBytes");
    }

    [Fact]
    public async Task CopyFileAsync_WhenNextcloudSendsMoreThanAllowed_StopsWithAnError()
    {
        using var nextcloud = new FakeNextcloud();
        nextcloud.AddFile("big.bin", new string('x', 100), Modified);
        using var http = new HttpClient(nextcloud);
        using var copy = new MemoryStream();

        var copying = () => Client(http).CopyFileAsync("ana", "big.bin", copy, maximumBytes: 10, Token);

        (await copying.Should().ThrowAsync<NextcloudException>()).Which.Message.Should().Contain("big.bin");
        copy.Length.Should().BeLessThanOrEqualTo(10);
    }

    private static NextcloudClient Client(HttpClient http, string password = FakeNextcloud.Password, string address = "https://cloud.example.org/", long maximumListingBytes = 1_048_576) =>
        new(http, new NextcloudServer(new Uri(address), "ana", password), maximumListingBytes);
}
