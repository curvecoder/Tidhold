using System.Net;
using AwesomeAssertions;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>How CalDAV and CardDAV clients find the calendars and address books of an account, and who may (ADR 0045).</summary>
public sealed class CalendarDiscoveryTests
{
    private const string PrincipalProperties =
        """
        <?xml version="1.0" encoding="UTF-8"?>
        <A:propfind xmlns:A="DAV:" xmlns:B="urn:ietf:params:xml:ns:caldav" xmlns:C="urn:ietf:params:xml:ns:carddav">
          <A:prop><A:current-user-principal/><A:principal-URL/><A:displayname/><A:resourcetype/><B:calendar-home-set/><C:addressbook-home-set/></A:prop>
        </A:propfind>
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("GET", "/.well-known/caldav")]
    [InlineData("PROPFIND", "/.well-known/caldav")]
    [InlineData("PROPFIND", "/.well-known/carddav")]
    public async Task WellKnown_WhenAClientLooksForTheService_IsSentToThePrincipal(string method, string path)
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path), Token);

        response.StatusCode.Should().Be(HttpStatusCode.MovedPermanently);
        (response.Headers.Location?.OriginalString ?? string.Empty).Should().Be("/dav-principal/");
    }

    [Fact]
    public async Task Propfind_OnThePrincipal_GivesTheAccountAndItsTwoHomes()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await CalendarDeviceAsync(factory, ana, "ana");

        using var response = await client.SendAsync(Propfind("/dav-principal/", "0", PrincipalProperties), Token);
        var principal = ResponseOf(await MultistatusAsync(response), "/dav-principal/");

        Found(principal, WebDav + "current-user-principal").Value.Should().Be("/dav-principal/");
        Found(principal, WebDav + "principal-URL").Value.Should().Be("/dav-principal/");
        Found(principal, CalDav + "calendar-home-set").Value.Should().Be("/dav-calendars/");
        Found(principal, CardDav + "addressbook-home-set").Value.Should().Be("/dav-contacts/");
        Found(principal, WebDav + "resourcetype").Element(WebDav + "principal").Should().NotBeNull();
    }

    [Fact]
    public async Task Propfind_OnTheCalendarHomeAtFirstUse_ListsADefaultCalendarForEventsAndTasks()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await CalendarDeviceAsync(factory, ana, "ana");

        using var response = await client.SendAsync(Propfind("/dav-calendars/", "1"), Token);
        var document = await MultistatusAsync(response);
        var hrefs = Hrefs(document);

        hrefs.Should().HaveCount(2).And.Contain("/dav-calendars/");
        var calendar = ResponseOf(document, hrefs[1]);
        hrefs[1].Should().MatchRegex("^/dav-calendars/[0-9a-f]{32}/$");
        Found(calendar, WebDav + "resourcetype").Element(CalDav + "calendar").Should().NotBeNull();
        Found(calendar, WebDav + "displayname").Value.Should().Be("Calendar");
        Found(calendar, CalDav + "supported-calendar-component-set").Elements(CalDav + "comp").Select(comp => comp.Attribute("name")?.Value)
            .Should().BeEquivalentTo("VEVENT", "VTODO");
    }

    [Fact]
    public async Task Propfind_OnTheContactsHomeTwice_CreatesOneDefaultAddressBook()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await CalendarDeviceAsync(factory, ana, "ana");

        (await client.SendAsync(Propfind("/dav-contacts/", "1"), Token)).Dispose();
        using var response = await client.SendAsync(Propfind("/dav-contacts/", "1"), Token);
        var document = await MultistatusAsync(response);
        var hrefs = Hrefs(document);

        hrefs.Should().HaveCount(2);
        Found(ResponseOf(document, hrefs[1]), WebDav + "resourcetype").Element(CardDav + "addressbook").Should().NotBeNull();
        Found(ResponseOf(document, hrefs[1]), WebDav + "displayname").Value.Should().Be("Contacts");
    }

    [Fact]
    public async Task Propfind_WhenAPropertyIsUnknown_ReportsItAsNotFound()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await CalendarDeviceAsync(factory, ana, "ana");
        const string body = "<d:propfind xmlns:d=\"DAV:\" xmlns:x=\"urn:example\"><d:prop><d:displayname/><x:unknown/></d:prop></d:propfind>";

        using var response = await client.SendAsync(Propfind("/dav-principal/", "0", body), Token);
        var principal = ResponseOf(await MultistatusAsync(response), "/dav-principal/");

        Found(principal, WebDav + "displayname").Value.Should().Be("ana");
        Missing(principal).Should().Equal((System.Xml.Linq.XNamespace)"urn:example" + "unknown");
    }

    [Fact]
    public async Task Propfind_WhenTheDepthIsInfinity_IsRefused()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await CalendarDeviceAsync(factory, ana, "ana");

        using var response = await client.SendAsync(Propfind("/dav-calendars/", "infinity"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Options_OnTheCalendarHome_AdvertisesCalendarAccessAndAddressBooks()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await CalendarDeviceAsync(factory, ana, "ana");

        using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Options, "/dav-calendars/"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        string.Join(',', response.Headers.GetValues("DAV")).Should().Contain("calendar-access").And.Contain("addressbook");
        string.Join(',', response.Content.Headers.Allow).Should().Contain("REPORT");
    }

    [Fact]
    public async Task Propfind_WithoutAPassword_AsksForOne()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.SendAsync(Propfind("/dav-principal/", "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        response.Headers.WwwAuthenticate.ToString().Should().StartWith("Basic");
    }

    [Theory]
    [InlineData("/dav-principal/")]
    [InlineData("/dav-calendars/")]
    [InlineData("/dav-contacts/")]
    public async Task Propfind_WithAPasswordForFiles_IsForbidden(string path)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DavTestClients.DeviceAsync(factory, ana, "ana", "Laptop");

        using var response = await client.SendAsync(Propfind(path, "0"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Propfind_WithAPasswordLimitedToAFolder_IsForbidden()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("KeePass");
        using var client = await DavTestClients.FolderDeviceAsync(factory, ana, "ana", "KeePass");

        using var response = await client.SendAsync(Propfind("/dav-calendars/", "1"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("/dav/")]
    [InlineData("/dav-shares/")]
    public async Task Propfind_OnFilesWithAPasswordForCalendars_IsForbidden(string path)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await CalendarDeviceAsync(factory, ana, "ana");

        using var response = await client.SendAsync(Propfind(path, "1"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("calendars", "KeePass")]
    [InlineData("everything", null)]
    public async Task CreateAppPassword_WhenTheScopeIsUnknownOrHasAFolder_IsRefused(string scope, string? folder)
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("KeePass");

        using var response = await RequestScopedPasswordAsync(ana, scope, folder);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ListAppPasswords_WhenOneOpensCalendars_GivesItsScope()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        (await RequestScopedPasswordAsync(ana, "calendars")).Dispose();
        await DavTestClients.CreateAppPasswordAsync(ana, "Laptop");

        var listed = (await ana.GetJsonAsync("/api/account/app-passwords")).EnumerateArray().ToList();

        listed.Select(password => password.GetProperty("scope").GetString()).Should().BeEquivalentTo("calendars", "files");
    }

    [Fact]
    public async Task Propfind_WhenCalendarsAreSwitchedOff_IsNotFound()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Calendars:Enabled"] = "false" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var state = await ana.Api.GetStateAsync(Token);

        using var response = await RequestScopedPasswordAsync(ana, "calendars");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        state.GetProperty("modules").EnumerateArray().Select(module => module.GetString()).Should().NotContain("calendars");
    }

    [Theory]
    [InlineData("MaximumCollectionsPerAccount", "1")]
    [InlineData("MaximumObjectsPerCollection", "0")]
    [InlineData("MaximumObjectBytes", "100")]
    [InlineData("MaximumRequestBytes", "100")]
    [InlineData("MaximumMultigetHrefs", "0")]
    [InlineData("ChangeRetentionDays", "-1")]
    [InlineData("NameMaximumLength", "201")]
    [InlineData("MaximumSyncResults", "0")]
    [InlineData("ObjectsPerRead", "0")]
    [InlineData("ObjectsPerRead", "501")]
    [InlineData("MaximumImportBytes", "100")]
    [InlineData("MaximumImportObjects", "0")]
    public void Start_WhenACalendarSettingIsOutOfRange_FailsNamingIt(string name, string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [$"Tidhold:Calendars:{name}"] = value });

        var start = () => factory.Services;

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain($"Tidhold:Calendars:{name}");
    }
}
