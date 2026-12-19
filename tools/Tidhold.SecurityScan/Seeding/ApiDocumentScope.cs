using System.Text.Json.Nodes;

namespace Tidhold.SecurityScan.Seeding;

/// <summary>
/// Removes from the API document the routes the scanners must not attack (ADR 0014). ZAP's API scan does not reliably
/// honour its own exclusion list, so a route it must not reach is left out of what it imports.
/// </summary>
internal static class ApiDocumentScope
{
    public static string Without(string document, IReadOnlyList<string> excludedRoutes)
    {
        var root = JsonNode.Parse(document);
        if (excludedRoutes.Count == 0 || root?["paths"] is not JsonObject paths)
        {
            return document;
        }

        foreach (var route in paths.Select(path => path.Key).Where(route => excludedRoutes.Any(excluded => IsAtOrBelow(route, excluded))).ToList())
        {
            paths.Remove(route);
        }

        return root.ToJsonString();
    }

    private static bool IsAtOrBelow(string route, string excluded) =>
        string.Equals(route, excluded, StringComparison.Ordinal) || route.StartsWith(excluded + "/", StringComparison.Ordinal);
}
