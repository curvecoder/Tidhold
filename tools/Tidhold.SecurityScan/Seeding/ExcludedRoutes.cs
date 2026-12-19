using System.Text.Json;

namespace Tidhold.SecurityScan.Seeding;

/// <summary>Reads <c>security/excluded-routes.json</c>: the routes no scanner attacks, each with its reason.</summary>
internal static class ExcludedRoutes
{
    public static async Task<IReadOnlyList<string>> ReadAsync(string path, CancellationToken cancellationToken)
    {
        if (path.Length == 0)
        {
            return [];
        }

        var stream = File.OpenRead(path);
        await using (stream.ConfigureAwait(false))
        {
            var file = await JsonSerializer.DeserializeAsync<ExcludedRoutesFile>(stream, JsonSerializerOptions.Web, cancellationToken).ConfigureAwait(false);
            return [.. (file?.Excluded ?? []).Select(entry => entry.Route)];
        }
    }

    private sealed record ExcludedRoutesFile(IReadOnlyList<ExcludedRoute> Excluded);

    private sealed record ExcludedRoute(string Route, string Reason);
}
