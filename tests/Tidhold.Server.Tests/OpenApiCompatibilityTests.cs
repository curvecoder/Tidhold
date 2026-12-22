using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>What the check of the published API document counts as a breaking change, and what it lets through.</summary>
public sealed class OpenApiCompatibilityTests
{
    private const string Published = """
        {"paths":{"/api/v1/files/list":{"get":{
            "parameters":[{"name":"path","in":"query","schema":{"type":"string"}}],
            "responses":{"200":{"content":{"application/json":{"schema":{"$ref":"#/components/schemas/FolderListing"}}}}}}},
          "/api/v1/files/folders":{"post":{
            "requestBody":{"content":{"application/json":{"schema":{"type":"object","properties":{"path":{"type":"string"}},"required":["path"]}}}},
            "responses":{"201":{}}}}},
         "components":{"schemas":{"FolderListing":{"type":"object","properties":{"path":{"type":"string"},"size":{"type":"integer","format":"int64"}}}}}}
        """;

    [Theory]
    [InlineData("\"/api/v1/files/list\":", "\"/api/v1/files/listing\":", "/api/v1/files/list")]
    [InlineData("\"get\":{", "\"put\":{", "get /api/v1/files/list")]
    [InlineData("\"name\":\"path\",\"in\":\"query\"", "\"name\":\"folder\",\"in\":\"query\"", "parameter path")]
    [InlineData("\"properties\":{\"path\":{\"type\":\"string\"},\"size\"", "\"properties\":{\"where\":{\"type\":\"string\"},\"size\"", "FolderListing.path")]
    [InlineData("\"format\":\"int64\"", "\"format\":\"int32\"", "FolderListing.size")]
    [InlineData("\"size\":{\"type\":\"integer\"", "\"size\":{\"type\":\"string\"", "FolderListing.size")]
    [InlineData("\"responses\":{\"201\":{}}", "\"responses\":{\"200\":{}}", "201")]
    [InlineData("\"required\":[\"path\"]", "\"required\":[\"path\",\"name\"]", "name")]
    public void Breaks_WhenTheNewDocumentChangesWhatAClientUses_NamesTheChange(string before, string after, string named)
    {
        var current = Published.Replace(before, after, StringComparison.Ordinal);

        var breaks = OpenApiCompatibility.Breaks(Parse(Published), Parse(current));

        breaks.Should().ContainSingle().Which.Should().Contain(named);
    }

    [Theory]
    [InlineData("\"components\":{", "\"components\":{\"schemas2\":{},")]
    [InlineData("\"paths\":{", "\"paths\":{\"/api/v1/status\":{\"get\":{\"responses\":{\"200\":{}}}},")]
    [InlineData("\"size\":{\"type\":\"integer\",\"format\":\"int64\"}", "\"size\":{\"type\":\"integer\",\"format\":\"int64\"},\"name\":{\"type\":\"string\"}")]
    [InlineData("\"responses\":{\"201\":{}}", "\"responses\":{\"201\":{},\"409\":{}}")]
    public void Breaks_WhenTheNewDocumentOnlyAdds_FindsNothing(string before, string after)
    {
        var current = Published.Replace(before, after, StringComparison.Ordinal);

        OpenApiCompatibility.Breaks(Parse(Published), Parse(current)).Should().BeEmpty();
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
