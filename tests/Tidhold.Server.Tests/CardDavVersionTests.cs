using System.Net;
using System.Xml.Linq;
using AwesomeAssertions;
using static Tidhold.Server.Tests.PimTestClients;

namespace Tidhold.Server.Tests;

/// <summary>Cards in vCard 3.0 and 4.0, stored as sent, and the version a client asks for in a report (RFC 6352 5.1.1).</summary>
public sealed class CardDavVersionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Propfind_WhenAnAddressBookIsAsked_AdvertisesVCard3And4()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await FirstCollectionAsync(test.Client, "/dav-contacts/");
        const string body = """<d:propfind xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav"><d:prop><card:supported-address-data/></d:prop></d:propfind>""";

        using var response = await test.Client.SendAsync(Propfind(book, "0", body), Token);
        var supported = Found(ResponseOf(await MultistatusAsync(response), book), CardDav + "supported-address-data");

        supported.Elements(CardDav + "address-data-type").Select(type => (type.Attribute("content-type")?.Value, type.Attribute("version")?.Value))
            .Should().BeEquivalentTo([("text/vcard", "3.0"), ("text/vcard", "4.0")]);
    }

    [Fact]
    public async Task Put_WhenTheCardIsVersion4_IsStoredAndServedAsSent()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await FirstCollectionAsync(test.Client, "/dav-contacts/");
        var card = Card4("urn:uuid:5e1f", "Ana Lopez", "NOTE:A note long enough to be folded over two lines by the clien\r\n t that wrote it.");

        using var put = await test.Client.SendAsync(Put($"{book}ana.vcf", card, create: true, mediaType: "text/vcard"), Token);
        using var get = await test.Client.GetAsync($"{book}ana.vcf", Token);

        put.StatusCode.Should().Be(HttpStatusCode.Created, await put.Content.ReadAsStringAsync(Token));
        (await get.Content.ReadAsStringAsync(Token)).Should().Be(card);
    }

    [Fact]
    public async Task Put_WhenTheCardIsVersion21_IsRefusedWithSupportedAddressData()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await FirstCollectionAsync(test.Client, "/dav-contacts/");

        using var response = await test.Client.SendAsync(Put($"{book}old.vcf", "BEGIN:VCARD\r\nVERSION:2.1\r\nFN:Ana\r\nEND:VCARD\r\n", create: true, mediaType: "text/vcard"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        XDocument.Parse(await response.Content.ReadAsStringAsync(Token)).Descendants(CardDav + "supported-address-data").Should().ContainSingle();
    }

    [Fact]
    public async Task Put_WhenAVersion4CardHoldsAnInlinePhotoPastTheLimit_IsRefusedWith413()
    {
        using var test = await PimTestAccount.StartAsync(("Tidhold:Calendars:MaximumObjectBytes", "2048"));
        var book = await FirstCollectionAsync(test.Client, "/dav-contacts/");
        var photo = "PHOTO:data:image/jpeg;base64," + new string('A', 4000);

        using var response = await test.Client.SendAsync(Put($"{book}photo.vcf", Card4("urn:uuid:photo", "Ana", photo), create: true, mediaType: "text/vcard"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task Multiget_WhenTheClientAsksVersion4_AnswersVersion4CardsAndRefusesToConvertTheOthers()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await FirstCollectionAsync(test.Client, "/dav-contacts/");
        await PutAsync(test.Client, $"{book}three.vcf", Card("urn:uuid:three", "Three"));
        await PutAsync(test.Client, $"{book}four.vcf", Card4("urn:uuid:four", "Four"));
        var query =
            $"""
            <card:addressbook-multiget xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav">
              <d:prop><d:getetag/><card:address-data content-type="text/vcard" version="4.0"/></d:prop>
              <d:href>{book}three.vcf</d:href>
              <d:href>{book}four.vcf</d:href>
            </card:addressbook-multiget>
            """;

        using var response = await test.Client.SendAsync(Report(book, query), Token);
        var document = await MultistatusAsync(response);
        var three = ResponseOf(document, $"{book}three.vcf");

        Found(ResponseOf(document, $"{book}four.vcf"), CardDav + "address-data").Value.Should().Contain("VERSION:4.0");
        (three.Element(WebDav + "status")?.Value).Should().Be("HTTP/1.1 415 Unsupported Media Type");
        three.Elements(WebDav + "error").Elements(CardDav + "supported-address-data-conversion").Should().ContainSingle();
    }

    [Fact]
    public async Task Multiget_WhenTheClientAsksNoVersion_AnswersEachCardAsStored()
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await FirstCollectionAsync(test.Client, "/dav-contacts/");
        await PutAsync(test.Client, $"{book}four.vcf", Card4("urn:uuid:four", "Four"));
        var query =
            $"""
            <card:addressbook-multiget xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav">
              <d:prop><card:address-data/></d:prop>
              <d:href>{book}four.vcf</d:href>
            </card:addressbook-multiget>
            """;

        using var response = await test.Client.SendAsync(Report(book, query), Token);

        Found(ResponseOf(await MultistatusAsync(response), $"{book}four.vcf"), CardDav + "address-data").Value.Should().Contain("VERSION:4.0");
    }

    [Theory]
    [InlineData("text/vcard", "2.1")]
    [InlineData("application/vcard+json", "4.0")]
    public async Task Query_WhenTheClientAsksAFormatTheServerDoesNotServe_IsRefusedWithSupportedAddressData(string contentType, string version)
    {
        using var test = await PimTestAccount.StartAsync();
        var book = await FirstCollectionAsync(test.Client, "/dav-contacts/");
        var query =
            $"""
            <card:addressbook-query xmlns:d="DAV:" xmlns:card="urn:ietf:params:xml:ns:carddav">
              <d:prop><card:address-data content-type="{contentType}" version="{version}"/></d:prop>
            </card:addressbook-query>
            """;

        using var response = await test.Client.SendAsync(Report(book, query), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        XDocument.Parse(await response.Content.ReadAsStringAsync(Token)).Descendants(CardDav + "supported-address-data").Should().ContainSingle();
    }

    private static string Card4(string uid, string name, params string[] extra) =>
        string.Join("\r\n", ["BEGIN:VCARD", "VERSION:4.0", $"UID:{uid}", $"FN:{name}", .. extra, "END:VCARD"]) + "\r\n";

    private static async Task PutAsync(HttpClient client, string path, string card)
    {
        using var response = await client.SendAsync(Put(path, card, create: true, mediaType: "text/vcard"), Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
    }
}
