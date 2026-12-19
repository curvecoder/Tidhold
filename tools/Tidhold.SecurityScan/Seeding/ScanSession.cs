using System.Text.Json;

namespace Tidhold.SecurityScan.Seeding;

/// <summary>What the scanners need to act as the seeded administrator, and the API document ZAP attacks.</summary>
internal sealed record ScanSession(string CookieHeader, string AntiforgeryHeader, string AntiforgeryToken, string PublicLinkPath, string ApiDocument)
{
    public const string SessionFile = "session.json";
    public const string ApiDocumentFile = "openapi.json";

    public async Task WriteAsync(string folder, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        var session = new { CookieHeader, AntiforgeryHeader, AntiforgeryToken, PublicLinkPath };
        await File.WriteAllTextAsync(Path.Combine(folder, SessionFile), JsonSerializer.Serialize(session, JsonSerializerOptions.Web), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(folder, ApiDocumentFile), ApiDocument, cancellationToken).ConfigureAwait(false);
    }
}
