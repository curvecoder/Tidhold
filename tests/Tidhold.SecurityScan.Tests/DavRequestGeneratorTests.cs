using System.Text;
using AwesomeAssertions;
using Tidhold.SecurityScan.DavFuzzing;

namespace Tidhold.SecurityScan.Tests;

public sealed class DavRequestGeneratorTests
{
    private const int Count = 2000;
    private const string UploadId = "3f2504e0-4f89-41d3-9a0c-0305e82c3301";
    private const string CanaryUri = "file:///C:/reports/dav-fuzz/xxe-canary.txt";

    private static readonly DavTargets Targets = new(
        "https://localhost:5001",
        "scanner",
        "Documents",
        "Documents/notes.txt",
        ["Documents", "Other"],
        "/dav-calendars/0f8fad5bd9cb469fa16570867728950e/",
        "/dav-contacts/7c9e6679742540de944be07fc1f90ae7/",
        CanaryUri,
        ["opaquelocktoken:1b4e28ba-2fa1-11d2-883f-0016d3cca427"],
        [UploadId]);

    [Fact]
    public void Next_WhenTheSeedIsTheSame_GeneratesTheSameRequests()
    {
        var first = Generate(seed: 1234);
        var second = Generate(seed: 1234);

        second.Select(Describe).Should().Equal(first.Select(Describe));
    }

    [Fact]
    public void Next_WhenTheSeedDiffers_GeneratesOtherRequests()
    {
        var first = Generate(seed: 1234);
        var second = Generate(seed: 4321);

        second.Select(Describe).Should().NotEqual(first.Select(Describe));
    }

    [Fact]
    public void Next_OverARun_SendsEveryWebDavCalDavAndCardDavMethodAndUnknownOnes()
    {
        string[] expected = ["OPTIONS", "PROPFIND", "PROPPATCH", "MKCOL", "GET", "HEAD", "PUT", "DELETE", "COPY", "MOVE", "LOCK", "UNLOCK", "REPORT", "MKCALENDAR", "POST"];

        var methods = Generate(seed: 5).Select(request => request.Method).ToHashSet(StringComparer.Ordinal);

        methods.Should().Contain(expected);
        methods.Except(expected, StringComparer.Ordinal).Should().NotBeEmpty("random method tokens are part of the grammar");
    }

    [Fact]
    public void Next_OverARun_AimsAtEveryRouteFamily()
    {
        var routes = Generate(seed: 6).Select(request => request.Route).ToList();

        routes.Should().Contain(route => route.StartsWith("/dav/", StringComparison.Ordinal))
            .And.Contain(route => route.StartsWith("/dav-shares/", StringComparison.Ordinal))
            .And.Contain(route => route.StartsWith("/dav-calendars/", StringComparison.Ordinal))
            .And.Contain(route => route.StartsWith("/dav-contacts/", StringComparison.Ordinal))
            .And.Contain(route => route.StartsWith("/dav-principal/", StringComparison.Ordinal))
            .And.Contain(route => route.StartsWith("/.well-known/", StringComparison.Ordinal));
    }

    [Fact]
    public void Next_OverARun_AimsAtEverySynchronisationRouteThatEnds()
    {
        string[] expected =
        [
            "GET /dav-sync/space", "GET /dav-sync/tree", "GET /dav-sync/changes", "GET /dav-sync/entry", "POST /dav-sync/uploads",
            "GET /dav-sync/uploads/{id}", "PUT /dav-sync/uploads/{id}", "DELETE /dav-sync/uploads/{id}", "POST /dav-sync/uploads/{id}/publish",
        ];

        var requests = Generate(seed: 13);

        requests.Select(request => $"{request.Method} {request.Route}").Should().Contain(expected);
        requests.Should().Contain(request => request.Path.Contains(UploadId, StringComparison.Ordinal), "a part only reaches its handler with an upload the server began")
            .And.NotContain(request => request.Route == "/dav-sync/events", "that stream stays open by design");
    }

    [Fact]
    public void Next_OverARun_SendsPartsWithTheirRealDigestMostOfTheTime()
    {
        var parts = Generate(seed: 14).Where(request => request is { Method: "PUT", Route: "/dav-sync/uploads/{id}" }).ToList();

        var valid = parts.Count(part => part.Headers.Any(header =>
            string.Equals(header.Name, "Tidhold-Sha256", StringComparison.Ordinal)
            && string.Equals(header.Value, Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(part.Body.Span)), StringComparison.Ordinal)));

        valid.Should().BeInRange(parts.Count / 2, parts.Count - 1);
    }

    [Fact]
    public void Next_OverARun_MutatesPathsWithTraversalAndEncodedSeparators()
    {
        var paths = Generate(seed: 7).Select(request => request.Path).ToList();

        paths.Should().Contain(path => path.Contains("%2e%2e", StringComparison.OrdinalIgnoreCase))
            .And.Contain(path => path.Contains("/../", StringComparison.Ordinal))
            .And.Contain(path => path.Contains("%2f", StringComparison.OrdinalIgnoreCase))
            .And.Contain(path => path.Contains('\\', StringComparison.Ordinal))
            .And.Contain(path => path.Contains("%00", StringComparison.Ordinal))
            .And.Contain(path => path.Contains("//", StringComparison.Ordinal));
    }

    [Fact]
    public void Next_OverARun_ReferencesTheCanaryFromAnExternalEntity()
    {
        var bodies = Generate(seed: 8).Select(request => Encoding.UTF8.GetString(request.Body.Span)).ToList();

        bodies.Should().Contain(body => body.Contains("<!ENTITY", StringComparison.Ordinal) && body.Contains(CanaryUri, StringComparison.Ordinal));
    }

    [Fact]
    public void Next_OverARun_KeepsMostBodiesWithinTheLimitsAndSendsSomeAbove()
    {
        var requests = Generate(seed: 9);

        var above = requests.Count(request => request.ExceedsLimit);

        above.Should().BeInRange(1, Count / 10);
    }

    [Fact]
    public void Next_OverARun_SendsMostlyValidCredentialsAndSometimesBrokenOrNone()
    {
        var credentials = Generate(seed: 10).Select(request => request.Credential).ToList();

        credentials.Count(credential => credential is DavCredential.Files or DavCredential.Calendars).Should().BeGreaterThan(Count * 3 / 4);
        credentials.Should().Contain(DavCredential.Broken).And.Contain(DavCredential.None);
    }

    [Fact]
    public void Next_OverARun_NeverPutsALineBreakInAHeader()
    {
        var values = Generate(seed: 11).SelectMany(request => request.Headers.Select(header => header.Name + header.Value).Append(request.BrokenAuthorization));

        values.Where(value => value.IndexOfAny(['\r', '\n', '\0']) >= 0).Should().BeEmpty();
    }

    [Fact]
    public void Next_OverARun_NumbersTheRequestsInOrder()
    {
        var numbers = Generate(seed: 12).Select(request => request.Number);

        numbers.Should().Equal(Enumerable.Range(1, Count));
    }

    private static List<DavRequest> Generate(int seed)
    {
        var generator = new DavRequestGenerator(seed, new DavFuzzSettings());
        return [.. Enumerable.Range(0, Count).Select(_ => generator.Next(Targets))];
    }

    private static string Describe(DavRequest request) =>
        DavReplayFile.Format(request, Targets.Origin, "request", bodyFile: null) + Convert.ToHexString(request.Body.Span) + request.Credential + request.BrokenAuthorization;
}
