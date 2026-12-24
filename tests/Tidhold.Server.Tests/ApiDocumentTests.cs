using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class ApiDocumentTests
{
    private const string DocumentPath = "/api/admin/openapi.json";

    private static readonly Dictionary<string, string> Enabled = new(StringComparer.Ordinal) { ["Tidhold:ApiDocument:Enabled"] = "true" };

    [Fact]
    public async Task GetDocument_WhenNotEnabled_ReturnsNotFound()
    {
        await using var factory = new TidholdServerFactory();
        var administrator = await AdministratorSession.StartAsync(factory, TestContext.Current.CancellationToken);

        using var response = await administrator.Client.GetAsync(new Uri(DocumentPath, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetDocument_WhenEnabledForAnAdministrator_ListsTheApiRoutes()
    {
        await using var factory = new TidholdServerFactory(Enabled);
        var administrator = await AdministratorSession.StartAsync(factory, TestContext.Current.CancellationToken);

        using var response = await administrator.Client.GetAsync(new Uri(DocumentPath, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var paths = (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("paths")
            .EnumerateObject().Select(path => path.Name).ToList();
        paths.Should().Contain(["/api/auth/sign-in", "/api/admin/users", "/api/shares"]);
    }

    [Fact]
    public async Task GetDocument_WhenEnabled_DescribesTheProblemsOfSignedInAndAnonymousRoutes()
    {
        await using var factory = new TidholdServerFactory(Enabled);
        var administrator = await AdministratorSession.StartAsync(factory, TestContext.Current.CancellationToken);

        using var response = await administrator.Client.GetAsync(new Uri(DocumentPath, UriKind.Relative), TestContext.Current.CancellationToken);

        var paths = (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("paths");
        Codes(paths, "/api/admin/users/{id}/disable", "post").Should().Contain(["401", "403", "404", "429"]);
        Codes(paths, "/api/auth/sign-in", "post").Should().Contain(["400", "413", "429"]).And.NotContain("401", "anyone may try to sign in");
    }

    [Fact]
    public async Task GetDocument_WhenEnabledForAUserWhoIsNotAnAdministrator_IsForbidden()
    {
        await using var factory = new TidholdServerFactory(Enabled);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");

        using var response = await ana.Api.Client.GetAsync(new Uri(DocumentPath, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task GetDocument_WhenEnabledWithoutSession_IsRefused()
    {
        await using var factory = new TidholdServerFactory(Enabled);
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(DocumentPath, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden);
    }

    private static List<string> Codes(JsonElement paths, string path, string method) =>
        paths.GetProperty(path).GetProperty(method).GetProperty("responses").EnumerateObject().Select(response => response.Name).ToList();
}
