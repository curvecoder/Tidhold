using System.Text.Json;

namespace Tidhold.SecurityScan.Seeding;

/// <summary>
/// What the scanners need to act as the seeded administrator, and the API document ZAP attacks. The account password is
/// kept for the WebDAV fuzzer, which must give it again to create its app passwords. The script deletes the file at the end
/// of the run, with the instance.
/// </summary>
internal sealed record ScanSession(string CookieHeader, string AntiforgeryHeader, string AntiforgeryToken, string PublicLinkPath, string ApiDocument, string AccountPassword)
{
    public const string SessionFile = "session.json";
    public const string ApiDocumentFile = "openapi.json";

    public async Task WriteAsync(string folder, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        var session = new SessionFileContent(CookieHeader, AntiforgeryHeader, AntiforgeryToken, PublicLinkPath, AccountPassword);
        await File.WriteAllTextAsync(Path.Combine(folder, SessionFile), JsonSerializer.Serialize(session, JsonSerializerOptions.Web), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(folder, ApiDocumentFile), ApiDocument, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads <c>session.json</c>. The API document, kept in its own file, is left empty.</summary>
    public static async Task<ScanSession> ReadAsync(string file, CancellationToken cancellationToken)
    {
        var stream = File.OpenRead(file);
        await using (stream.ConfigureAwait(false))
        {
            var content = await JsonSerializer.DeserializeAsync<SessionFileContent>(stream, JsonSerializerOptions.Web, cancellationToken).ConfigureAwait(false)
                ?? throw new SeedingException($"{file} holds no session.");
            return new ScanSession(content.CookieHeader, content.AntiforgeryHeader, content.AntiforgeryToken, content.PublicLinkPath, string.Empty, content.AccountPassword);
        }
    }

    private sealed record SessionFileContent(string CookieHeader, string AntiforgeryHeader, string AntiforgeryToken, string PublicLinkPath, string AccountPassword);
}
