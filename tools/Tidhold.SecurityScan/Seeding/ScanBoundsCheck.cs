using System.Net.Http.Json;
using System.Text.Json;

namespace Tidhold.SecurityScan.Seeding;

/// <summary>
/// Checks, after the scans, that the run stayed meaningful and contained: the administrator session still works, so that
/// the scans did not test only the sign-in wall, and no storage location points outside the throwaway data folder.
/// </summary>
internal sealed class ScanBoundsCheck(HttpClient client)
{
    private const string LocationsPath = "/api/admin/storage-locations";

    /// <summary>Reads the storage locations with the scanner's session, which also proves the session still works.</summary>
    /// <returns>Why the run cannot be trusted, or null when it stayed in bounds.</returns>
    public async Task<string?> FindProblemAsync(string cookieHeader, string dataDirectory, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(LocationsPath, UriKind.Relative));
        request.Headers.Add("Cookie", cookieHeader);
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return $"The scanner's administrator session no longer works ({LocationsPath} answered {(int)response.StatusCode}): "
                + "the scans after its loss tested only the sign-in wall. Exclude the route that ended it and run again.";
        }

        var locations = await response.Content.ReadFromJsonAsync<JsonElement>(JsonSerializerOptions.Web, cancellationToken).ConfigureAwait(false);
        var data = WithFinalSeparator(dataDirectory);
        var outside = locations.EnumerateArray()
            .Select(location => location.GetProperty("rootPath").GetString() ?? string.Empty)
            .Where(root => !WithFinalSeparator(root).StartsWith(data, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return outside.Count == 0
            ? null
            : $"The scan registered storage locations outside the throwaway data folder: {string.Join(", ", outside)}. Check those folders for files left by the scan.";
    }

    private static string WithFinalSeparator(string folder)
    {
        var full = Path.GetFullPath(folder);
        return Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar;
    }
}
