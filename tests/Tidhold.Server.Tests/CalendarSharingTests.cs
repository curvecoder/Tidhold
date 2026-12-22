using System.Net;
using AwesomeAssertions;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Calendars and address books managed from the interface, and shared with accounts and groups (ADR 0045).</summary>
public sealed class CalendarSharingTests
{
    private const string Collections = "/api/collections";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_AtFirstUse_GivesADefaultCalendarAndAddressBookWithTheirAddresses()
    {
        using var test = await PimTestAccount.StartAsync();

        var owned = (await test.Session.GetJsonAsync(Collections)).GetProperty("owned").EnumerateArray().ToList();

        owned.Select(collection => collection.GetProperty("kind").GetString()).Should().BeEquivalentTo("calendar", "addressbook");
        owned.Single(collection => string.Equals(collection.GetProperty("kind").GetString(), "calendar", StringComparison.Ordinal)).GetProperty("href").GetString()
            .Should().MatchRegex("^/dav-calendars/[0-9a-f]{32}/$");
    }

    [Fact]
    public async Task Collections_WhenCreatedRenamedThenDeleted_ChangeWhatClientsSee()
    {
        using var test = await PimTestAccount.StartAsync();
        var id = await CreateAsync(test.Session, "calendar", "Work");
        var href = $"/dav-calendars/{id:N}/";

        using var rename = await test.Session.Api.PutAsync($"{Collections}/{id}", new { name = "Office" }, Token);
        using var renamed = await test.Client.SendAsync(Propfind(href, "0"), Token);
        var name = Found(ResponseOf(await MultistatusAsync(renamed), href), WebDav + "displayname").Value;
        using var delete = await test.Session.Api.DeleteAsync($"{Collections}/{id}", Token);
        using var gone = await test.Client.SendAsync(Propfind(href, "0"), Token);

        rename.StatusCode.Should().Be(HttpStatusCode.NoContent, await rename.Content.ReadAsStringAsync(Token));
        name.Should().Be("Office");
        delete.StatusCode.Should().Be(HttpStatusCode.NoContent);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("journal", "Diary")]
    [InlineData("calendar", "")]
    public async Task Create_WhenTheKindOrTheNameIsNotValid_IsRefused(string kind, string name)
    {
        using var test = await PimTestAccount.StartAsync();

        using var response = await test.Session.Api.PostAsync(Collections, new { kind, name }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WhenTheAccountHoldsTheMostCollections_IsRefused()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumCollectionsPerAccount", "2"));
        _ = await test.Session.GetJsonAsync(Collections);

        using var response = await test.Session.Api.PostAsync(Collections, new { kind = "calendar", name = "Third" }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Grant_ReadToAnAccount_ShowsTheCalendarInTheirHomeAsReadOnly()
    {
        using var test = await PimTestAccount.StartAsync();
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using var _ = bob;
        using var __ = bobClient;
        var id = await CreateAsync(test.Session, "calendar", "Family");
        var href = $"/dav-calendars/{id:N}/";
        (await test.Client.SendAsync(Put($"{href}dinner.ics", Event("dinner"), create: true), Token)).Dispose();

        using var grant = await GrantAsync(test.Session, id, "user", bob.UserId, "read");
        using var home = await bobClient.SendAsync(Propfind("/dav-calendars/", "1"), Token);
        var document = await MultistatusAsync(home);
        using var read = await bobClient.GetAsync(new Uri($"{href}dinner.ics", UriKind.Relative), Token);
        using var write = await bobClient.SendAsync(Put($"{href}lunch.ics", Event("lunch"), create: true), Token);
        using var delete = await bobClient.SendAsync(Delete($"{href}dinner.ics"), Token);
        var shared = (await bob.GetJsonAsync(Collections)).GetProperty("shared").EnumerateArray().ToList();

        grant.StatusCode.Should().Be(HttpStatusCode.NoContent);
        Hrefs(document).Should().Contain(href);
        var privileges = Found(ResponseOf(document, href), WebDav + "current-user-privilege-set").Descendants().Select(element => element.Name.LocalName).ToList();
        privileges.Should().Contain("read").And.NotContain("write-content");
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        write.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        delete.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        shared.Select(collection => (collection.GetProperty("name").GetString(), collection.GetProperty("ownerName").GetString(), collection.GetProperty("right").GetString()))
            .Should().Equal(("Family", "ana", "read"));
    }

    [Fact]
    public async Task Grant_WriteToAGroup_LetsAMemberAddCards()
    {
        using var test = await PimTestAccount.StartAsync();
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using var _ = bob;
        using var __ = bobClient;
        var group = await test.Factory.CreateGroupAsync("Family", test.Session.UserId, bob.UserId);
        var id = await CreateAsync(test.Session, "addressbook", "Household");
        var href = $"/dav-contacts/{id:N}/";

        using var grant = await GrantAsync(test.Session, id, "group", group, "write");
        using var put = await bobClient.SendAsync(Put($"{href}plumber.vcf", Card("plumber", "Plumber"), create: true, mediaType: "text/vcard"), Token);
        using var read = await test.Client.GetAsync(new Uri($"{href}plumber.vcf", UriKind.Relative), Token);
        using var rename = await bobClient.SendAsync(Proppatch(href, "<d:propertyupdate xmlns:d=\"DAV:\"><d:set><d:prop><d:displayname>Mine</d:displayname></d:prop></d:set></d:propertyupdate>"), Token);

        grant.StatusCode.Should().Be(HttpStatusCode.NoContent);
        put.StatusCode.Should().Be(HttpStatusCode.Created);
        read.StatusCode.Should().Be(HttpStatusCode.OK);
        ((int)rename.StatusCode).Should().BeOneOf(207, 403);
        (await rename.Content.ReadAsStringAsync(Token)).Should().NotContain("200 OK");
    }

    [Fact]
    public async Task Revoke_WhenTheOwnerRemovesTheGrant_TakesTheCalendarAwayFromTheAccount()
    {
        using var test = await PimTestAccount.StartAsync();
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using var _ = bob;
        using var __ = bobClient;
        var id = await CreateAsync(test.Session, "calendar", "Family");
        (await GrantAsync(test.Session, id, "user", bob.UserId, "write")).Dispose();

        using var revoke = await test.Session.Api.DeleteAsync($"{Collections}/{id}/grants/user/{bob.UserId}", Token);
        using var propfind = await bobClient.SendAsync(Propfind($"/dav-calendars/{id:N}/", "0"), Token);

        revoke.StatusCode.Should().Be(HttpStatusCode.NoContent);
        propfind.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Manage_ByAnotherAccountEvenWithWrite_IsNotFound()
    {
        using var test = await PimTestAccount.StartAsync();
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using var _ = bob;
        using var __ = bobClient;
        var carl = await test.Factory.CreateUserAsync("carl");
        var id = await CreateAsync(test.Session, "calendar", "Family");
        (await GrantAsync(test.Session, id, "user", bob.UserId, "write")).Dispose();

        using var rename = await bob.Api.PutAsync($"{Collections}/{id}", new { name = "Mine" }, Token);
        using var grant = await GrantAsync(bob, id, "user", carl, "read");
        using var delete = await bob.Api.DeleteAsync($"{Collections}/{id}", Token);

        rename.StatusCode.Should().Be(HttpStatusCode.NotFound);
        grant.StatusCode.Should().Be(HttpStatusCode.NotFound);
        delete.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("user", "manage")]
    [InlineData("robot", "read")]
    public async Task Grant_WhenTheRightOrTheKindIsNotOffered_IsRefused(string kind, string right)
    {
        using var test = await PimTestAccount.StartAsync();
        var bob = await test.Factory.CreateUserAsync("bob");
        var id = await CreateAsync(test.Session, "calendar", "Family");

        using var response = await GrantAsync(test.Session, id, kind, bob, right);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Grant_WhenTheOwnerIsDisabled_GivesNothing()
    {
        using var test = await PimTestAccount.StartAsync();
        var (bob, bobClient) = await test.AddAccountAsync("bob");
        using var _ = bob;
        using var __ = bobClient;
        var id = await CreateAsync(test.Session, "calendar", "Family");
        (await GrantAsync(test.Session, id, "user", bob.UserId, "read")).Dispose();

        await test.Factory.DisableAsync(test.Session.UserId);
        using var propfind = await bobClient.SendAsync(Propfind($"/dav-calendars/{id:N}/", "0"), Token);

        propfind.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Proppatch_ByTheOwner_StoresTheNameAndTheColor()
    {
        using var test = await PimTestAccount.StartAsync();
        var calendar = await FirstCollectionAsync(test.Client, "/dav-calendars/");
        const string update =
            """
            <d:propertyupdate xmlns:d="DAV:" xmlns:a="http://apple.com/ns/ical/">
              <d:set><d:prop><d:displayname>Home</d:displayname><a:calendar-color>#3366CCFF</a:calendar-color></d:prop></d:set>
            </d:propertyupdate>
            """;

        using var patch = await test.Client.SendAsync(Proppatch(calendar, update), Token);
        var owned = (await test.Session.GetJsonAsync(Collections)).GetProperty("owned").EnumerateArray()
            .Single(collection => string.Equals(collection.GetProperty("kind").GetString(), "calendar", StringComparison.Ordinal));

        patch.StatusCode.Should().Be((HttpStatusCode)207);
        owned.GetProperty("name").GetString().Should().Be("Home");
        owned.GetProperty("color").GetString().Should().Be("#3366CCFF");
    }

    private static async Task<Guid> CreateAsync(ShareTestSession session, string kind, string name)
    {
        using var response = await session.Api.PostAsync(Collections, new { kind, name }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.ReadJsonAsync(Token)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> GrantAsync(ShareTestSession session, Guid id, string kind, Guid grantee, string right) =>
        session.Api.PutAsync($"{Collections}/{id}/grants", new { kind, id = grantee, right }, Token);
}
