using System.Text.Json;
using AwesomeAssertions;
using Tidhold.SecurityScan.Seeding;

namespace Tidhold.SecurityScan.Tests;

public sealed class ApiDocumentScopeTests
{
    private const string Document = """
        {"openapi":"3.1.1","paths":{
          "/api/account/authenticator/disable":{},
          "/api/account/authenticator":{},
          "/api/account/groups":{},
          "/api/admin/storage-locations/{id}":{},
          "/api/admin/storage-locationsx":{}
        }}
        """;

    [Fact]
    public void Without_WhenARouteIsExcluded_RemovesItAndTheRoutesBelowIt()
    {
        var scoped = ApiDocumentScope.Without(Document, ["/api/account/authenticator", "/api/admin/storage-locations"]);

        Paths(scoped).Should().BeEquivalentTo("/api/account/groups", "/api/admin/storage-locationsx");
    }

    [Fact]
    public void Without_WhenNothingIsExcluded_KeepsEveryRoute()
    {
        Paths(ApiDocumentScope.Without(Document, [])).Should().HaveCount(5);
    }

    private static List<string> Paths(string document) =>
        [.. JsonDocument.Parse(document).RootElement.GetProperty("paths").EnumerateObject().Select(path => path.Name)];
}
