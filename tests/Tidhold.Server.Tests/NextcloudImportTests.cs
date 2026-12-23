using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Calendars;
using Tidhold.Server.Data;
using Tidhold.Server.Nextcloud;

namespace Tidhold.Server.Tests;

/// <summary>The request <c>tidholdctl import-nextcloud</c> leaves for the server, applied at its start (ADR 0052).</summary>
public sealed class NextcloudImportTests
{
    private const string FamilyCalendar = """
        BEGIN:VCALENDAR
        VERSION:2.0
        PRODID:-//Nextcloud calendar//EN
        BEGIN:VEVENT
        UID:dinner-1@nextcloud
        DTSTAMP:20261201T100000Z
        DTSTART:20261224T190000Z
        DTEND:20261224T220000Z
        SUMMARY:Christmas dinner
        END:VEVENT
        BEGIN:VEVENT
        UID:walk-1@nextcloud
        DTSTAMP:20261201T100000Z
        DTSTART:20261226T140000Z
        DTEND:20261226T160000Z
        SUMMARY:Walk by the sea
        END:VEVENT
        END:VCALENDAR
        """;

    private const string Contacts = """
        BEGIN:VCARD
        VERSION:3.0
        UID:ben-1@nextcloud
        FN:Ben Martin
        TEL:+33 6 00 00 00 00
        END:VCARD
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NextcloudImport_WhenTheAccountIsNew_CreatesItWithItsHomeAndAnInvitationLink()
    {
        using var factory = new TidholdServerFactory();

        var (request, token) = await ApplyAsync(factory, new ImportRequest("ana", "Ana Martin"));
        var user = await factory.FindUserAsync("ana");
        var result = await ReadResultAsync(request);
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var opened = await visitor.PostAsync("/api/auth/link", new { token }, Token);

        File.Exists(request).Should().BeFalse();
        user.DisplayName.Should().Be("Ana Martin");
        result["account"].Should().Be("created");
        Directory.Exists(result["home"]).Should().BeTrue();
        result.Should().ContainKey("link-expires-at");
        opened.StatusCode.Should().Be(HttpStatusCode.OK);
        (await opened.ReadJsonAsync(Token)).GetProperty("purpose").GetString().Should().Be("invitation");
    }

    [Fact]
    public async Task NextcloudImport_WhenItBringsACalendarAndAnAddressBook_ImportsThemUnderTheirNames()
    {
        using var factory = new TidholdServerFactory();

        var (request, _) = await ApplyAsync(factory, new ImportRequest("ana", "Ana Martin")
        {
            Calendars = [("Family", "#1E88E5", FamilyCalendar)],
            AddressBooks = [("Friends", Contacts)],
        });
        var result = await ReadResultAsync(request);

        var collections = await CollectionsOfAsync(factory, "ana");
        collections.Should().ContainSingle(collection => collection.Kind == PimKind.Calendar && collection.Name == "Family" && collection.Color == "#1E88E5")
            .Which.Objects.Should().Be(2);
        collections.Should().ContainSingle(collection => collection.Kind == PimKind.AddressBook && collection.Name == "Friends")
            .Which.Objects.Should().Be(1);
        result["collection-1"].Should().StartWith("calendar\tFamily\t2\t0\t0\t0");
        result["collection-2"].Should().StartWith("address-book\tFriends\t1\t0\t0\t0");
    }

    [Fact]
    public async Task NextcloudImport_WhenAppliedTwice_AddsNoCollectionNorObjectTwice()
    {
        using var factory = new TidholdServerFactory();
        var import = new ImportRequest("ana", "Ana Martin") { Calendars = [("Family", "", FamilyCalendar)] };

        await ApplyAsync(factory, import);
        var (request, _) = await ApplyAsync(factory, import);
        var result = await ReadResultAsync(request);

        (await CollectionsOfAsync(factory, "ana")).Should().ContainSingle(collection => collection.Name == "Family")
            .Which.Objects.Should().Be(2);
        result["account"].Should().Be("existing");
        result["collection-1"].Should().StartWith("calendar\tFamily\t0\t0\t2\t0");
    }

    [Fact]
    public async Task NextcloudImport_WhenTheAccountExists_KeepsItsPasswordAndIssuesNoLink()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("ana");

        var (request, token) = await ApplyAsync(factory, new ImportRequest("ana", "Ana Martin"));
        var result = await ReadResultAsync(request);
        using var visitor = await ApiSession.StartAsync(factory, Token);
        using var opened = await visitor.PostAsync("/api/auth/link", new { token }, Token);
        using var signIn = await visitor.SignInAsync("ana", AccountSeeder.Password, Token);

        result["account"].Should().Be("existing");
        result.Should().NotContainKey("link-expires-at");
        opened.StatusCode.Should().Be(HttpStatusCode.NotFound);
        signIn.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task NextcloudImport_WhenTheAccountHasAQuota_SaysHowMuchRoomIsLeft()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Quotas:DefaultBytes"] = "1000" });

        var (request, _) = await ApplyAsync(factory, new ImportRequest("ana", "Ana Martin"));
        var result = await ReadResultAsync(request);

        result["space-left"].Should().Be("1000");
    }

    [Fact]
    public async Task NextcloudImport_WhenTheAccountHasNoQuota_SetsNoLimit()
    {
        using var factory = new TidholdServerFactory();

        var (request, _) = await ApplyAsync(factory, new ImportRequest("ana", "Ana Martin"));
        var result = await ReadResultAsync(request);

        result.Should().NotContainKey("space-left");
    }

    [Fact]
    public async Task NextcloudImport_WhenTheAccountIsAServiceAccount_RefusesIt()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, userName) = await administrator.CreateServiceAccountAsync("Home Assistant");

        var (request, _) = await ApplyAsync(factory, new ImportRequest(userName, "Home Assistant") { Calendars = [("Family", "", FamilyCalendar)] });

        File.Exists(request + ".refused").Should().BeTrue();
        File.Exists(request + ".result").Should().BeFalse();
        (await CollectionsOfAsync(factory, userName)).Should().NotContain(collection => collection.Name == "Family");
    }

    [Fact]
    public async Task NextcloudImport_WhenTheRequestIsLargerThanTheLimit_RefusesItWithoutCreatingTheAccount()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Migration:MaximumRequestBytes"] = "200" });

        var (request, _) = await ApplyAsync(factory, new ImportRequest("ana", "Ana Martin") { Calendars = [("Family", "", FamilyCalendar)] });

        File.Exists(request + ".refused").Should().BeTrue();
        using var scope = factory.Services.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().Users.AnyAsync(user => user.UserName == "ana", Token)).Should().BeFalse();
    }

    [Fact]
    public async Task NextcloudImport_WhenItsLinkWouldOutliveTheInvitationLifetime_RefusesIt()
    {
        using var factory = new TidholdServerFactory();

        var (request, _) = await ApplyAsync(factory, new ImportRequest("ana", "Ana Martin") { ExpiresAt = DateTimeOffset.UtcNow.AddDays(30) });

        File.Exists(request + ".refused").Should().BeTrue();
    }

    [Fact]
    public async Task NextcloudImport_WhenAFieldHoldsALineBreak_RefusesTheRequest()
    {
        using var factory = new TidholdServerFactory();
        var request = Path.Combine(factory.DataDirectory, "import-nextcloud");
        await File.WriteAllTextAsync(request, "user-name=ana\ndisplay-name=not base64!\n", Token);

        await factory.Services.GetRequiredService<NextcloudImportRequest>().ApplyAsync(Token);

        File.Exists(request + ".refused").Should().BeTrue();
    }

    /// <summary>Writes the request as tidholdctl does, then has the server read it as at its start.</summary>
    private static async Task<(string Request, string Token)> ApplyAsync(TidholdServerFactory factory, ImportRequest import)
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        var request = Path.Combine(factory.DataDirectory, "import-nextcloud");
        var content = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"user-name={import.UserName}\n")
            .Append(CultureInfo.InvariantCulture, $"display-name={Encode(import.DisplayName)}\n")
            .Append(CultureInfo.InvariantCulture, $"expires-at={(import.ExpiresAt ?? DateTimeOffset.UtcNow.AddDays(7)):O}\n")
            .Append(CultureInfo.InvariantCulture, $"token-hash={Base64Url.EncodeToString(SHA256.HashData(bytes))}\n");
        foreach (var (name, color, text) in import.Calendars)
        {
            content.Append(CultureInfo.InvariantCulture, $"calendar={Encode(name)},{Encode(color)},{Encode(text.ReplaceLineEndings("\r\n"))}\n");
        }

        foreach (var (name, text) in import.AddressBooks)
        {
            content.Append(CultureInfo.InvariantCulture, $"address-book={Encode(name)},{Encode(text.ReplaceLineEndings("\r\n"))}\n");
        }

        await File.WriteAllTextAsync(request, content.ToString(), Token);
        await factory.Services.GetRequiredService<NextcloudImportRequest>().ApplyAsync(Token);
        return (request, Base64Url.EncodeToString(bytes));
    }

    private static string Encode(string text) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));

    private static async Task<Dictionary<string, string>> ReadResultAsync(string request)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var collection = 0;
        foreach (var line in await File.ReadAllLinesAsync(request + ".result", Token))
        {
            var (key, value) = (line[..line.IndexOf('=', StringComparison.Ordinal)], line[(line.IndexOf('=', StringComparison.Ordinal) + 1)..]);
            result[string.Equals(key, "collection", StringComparison.Ordinal) ? $"collection-{++collection}" : key] = value;
        }

        return result;
    }

    private static async Task<List<CollectionSummary>> CollectionsOfAsync(TidholdServerFactory factory, string userName)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var owner = await database.Users.Where(user => user.UserName == userName).Select(user => user.Id).SingleAsync(Token);
        return await database.PimCollections
            .Where(collection => collection.OwnerId == owner && collection.DeletedAt == null)
            .Select(collection => new CollectionSummary(
                collection.Kind,
                collection.Name,
                collection.Color,
                database.PimObjects.Count(item => item.CollectionId == collection.Id)))
            .ToListAsync(Token);
    }

    private sealed record ImportRequest(string UserName, string DisplayName)
    {
        public IReadOnlyList<(string Name, string Color, string Text)> Calendars { get; init; } = [];

        public IReadOnlyList<(string Name, string Text)> AddressBooks { get; init; } = [];

        public DateTimeOffset? ExpiresAt { get; init; }
    }

    private sealed record CollectionSummary(PimKind Kind, string Name, string? Color, int Objects);
}
