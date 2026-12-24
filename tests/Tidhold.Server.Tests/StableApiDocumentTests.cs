using System.Net;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>
/// The OpenAPI document of <c>/api/v1</c>, public, and its published copy <c>docs/api/openapi-v1.json</c>. Run with
/// <c>TIDHOLD_API_SNAPSHOT_UPDATE=1</c> to write the copy again after an addition (ADR 0041).
/// </summary>
public sealed class StableApiDocumentTests
{
    private const string DocumentPath = "/api/v1/openapi.json";
    private const string UpdateVariable = "TIDHOLD_API_SNAPSHOT_UPDATE";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string PublishedPath => Path.Combine(SolutionDirectory.Path, "docs", "api", "openapi-v1.json");

    [Fact]
    public async Task Document_WithoutSignIn_ListsOnlyTheRoutesOpenToTokens()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri(DocumentPath, UriKind.Relative), Token);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var document = await response.ReadJsonAsync(Token);
        var paths = document.GetProperty("paths").EnumerateObject().Select(path => path.Name).ToList();
        paths.Should().Contain(["/api/v1/files/list", "/api/v1/chat/conversations/{id}/messages", "/api/v1/status"]);
        paths.Should().OnlyContain(path => path.StartsWith("/api/v1/", StringComparison.Ordinal));
        paths.Should().NotContain(path => path.Contains("/admin", StringComparison.Ordinal) || path.Contains("/account", StringComparison.Ordinal));
        document.GetProperty("components").GetProperty("securitySchemes").GetProperty("bearer").GetProperty("scheme").GetString().Should().Be("bearer");
    }

    [Fact]
    public async Task Document_ForEachRoute_DescribesTheProblemsItCanAnswer()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        var document = await (await client.GetAsync(new Uri(DocumentPath, UriKind.Relative), Token)).ReadJsonAsync(Token);

        foreach (var (path, method, operation) in Operations(document))
        {
            var codes = operation.GetProperty("responses").EnumerateObject().Select(response => response.Name).ToList();
            var expected = new List<string> { "400", "401", "403", "429" };
            if (operation.TryGetProperty("requestBody", out _))
            {
                expected.Add("413");
            }

            if (path.Contains('{', StringComparison.Ordinal))
            {
                expected.Add("404");
            }

            codes.Should().Contain(expected, $"{method} {path} can answer each of them, and a client needs to know their shape");
            operation.GetProperty("responses").GetProperty("401").GetProperty("content").GetProperty("application/problem+json")
                .GetProperty("schema").GetProperty("$ref").GetString().Should().Be("#/components/schemas/ProblemDetails");
        }

        document.GetProperty("components").GetProperty("schemas").GetProperty("ProblemDetails").GetProperty("properties")
            .EnumerateObject().Select(property => property.Name).Should().Contain(["title", "status", "detail", "errors"]);
    }

    [Fact]
    public async Task Document_ComparedWithThePublishedCopy_BreaksNothing()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();
        var current = await client.GetStringAsync(new Uri(DocumentPath, UriKind.Relative), Token);
        if (string.Equals(Environment.GetEnvironmentVariable(UpdateVariable), "1", StringComparison.Ordinal))
        {
            await File.WriteAllTextAsync(PublishedPath, Indented(current), Token);
        }

        File.Exists(PublishedPath).Should().BeTrue($"the published copy is written by running this test with {UpdateVariable}=1");
        var published = await File.ReadAllTextAsync(PublishedPath, Token);

        OpenApiCompatibility.Breaks(Parse(published), Parse(current)).Should().BeEmpty(
            $"a client written against /api/v1 must keep working. Add a new route or field instead, or publish /api/v2");
    }

    private static IEnumerable<(string Path, string Method, JsonElement Operation)> Operations(JsonElement document) =>
        document.GetProperty("paths").EnumerateObject()
            .SelectMany(path => path.Value.EnumerateObject()
                .Where(entry => entry.Name is "get" or "post" or "put" or "patch" or "delete")
                .Select(entry => (path.Name, entry.Name, entry.Value)));

    private static string Indented(string json)
    {
        using var document = JsonDocument.Parse(json);
        return JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
