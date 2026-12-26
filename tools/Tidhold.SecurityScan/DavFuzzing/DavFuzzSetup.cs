using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Tidhold.SecurityScan.Seeding;

namespace Tidhold.SecurityScan.DavFuzzing;

/// <summary>The app passwords the fuzzer signs in with. Only the sending of a request reads them.</summary>
internal sealed record DavCredentials(string UserName, string FilesPassword, string CalendarsPassword)
{
    /// <summary>The <c>Authorization</c> value of an app password, or null for a request sent without one.</summary>
    public string? Header(DavCredential credential) => credential switch
    {
        DavCredential.Files => Basic(FilesPassword),
        DavCredential.Calendars => Basic(CalendarsPassword),
        _ => null,
    };

    // Shown in logs and test failures instead of the passwords.
    public override string ToString() => $"App passwords of {UserName}";

    private string Basic(string password) => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{UserName}:{password}"));
}

/// <summary>What a run needs from the instance: its credentials and its targets.</summary>
internal sealed record DavFuzzPreparation(DavCredentials Credentials, DavTargets Targets);

/// <summary>
/// Prepares the seeded instance for the fuzzer with the scanner's session: an app password for the files and one for the
/// calendars and contacts (ADR 0045), and a calendar and an address book for REPORT and PUT to aim at.
/// </summary>
internal sealed class DavFuzzSetup(HttpClient client)
{
    private static readonly string[] ShareNames = ["Documents", "Shared", DavFuzzMarker.Prefix + "share", "%2e%2e"];

    public async Task<DavFuzzPreparation> PrepareAsync(ScanSession session, string origin, string canaryUri, CancellationToken cancellationToken)
    {
        // The account password is asked again, and the session has two factors (SecondFactorChangeGuard).
        var files = await CreateAppPasswordAsync(session, "files", cancellationToken).ConfigureAwait(false)
            ?? throw new SeedingException("The instance refused to create an app password for the files: is WebDAV switched off?");
        var calendars = await CreateAppPasswordAsync(session, "calendars", cancellationToken).ConfigureAwait(false);
        var calendarPath = calendars is null ? string.Empty : await CreateCollectionAsync(session, "calendar", cancellationToken).ConfigureAwait(false);
        var addressBookPath = calendars is null ? string.Empty : await CreateCollectionAsync(session, "addressbook", cancellationToken).ConfigureAwait(false);
        var credentials = new DavCredentials(InstanceSeeder.UserName, files, calendars ?? string.Empty);
        var targets = new DavTargets(origin, InstanceSeeder.UserName, InstanceSeeder.Folder, InstanceSeeder.File, ShareNames, calendarPath, addressBookPath, canaryUri, [], []);
        return new DavFuzzPreparation(credentials, targets);
    }

    /// <summary>Creates an application password of the account for one scope.</summary>
    /// <returns>The password, or null when the instance refuses the scope, as it does when calendars are switched off.</returns>
    private async Task<string?> CreateAppPasswordAsync(ScanSession session, string scope, CancellationToken cancellationToken)
    {
        var body = new { name = $"{DavFuzzMarker.Prefix}{scope}", currentPassword = session.AccountPassword, scope };
        using var response = await PostAsync(session, "/api/account/app-passwords", body, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        var created = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken).ConfigureAwait(false);
        return created.GetProperty("password").GetString();
    }

    private async Task<string> CreateCollectionAsync(ScanSession session, string kind, CancellationToken cancellationToken)
    {
        using var response = await PostAsync(session, "/api/collections", new { kind, name = DavFuzzMarker.Prefix + kind }, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var answer = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new SeedingException($"POST /api/collections answered {(int)response.StatusCode} for a {kind}: {answer}");
        }

        var created = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken).ConfigureAwait(false);
        return created.GetProperty("href").GetString() ?? throw new SeedingException($"POST /api/collections gave no address for the {kind}.");
    }

    private async Task<HttpResponseMessage> PostAsync(ScanSession session, string path, object body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative)) { Content = JsonContent.Create(body) };
        request.Headers.Add("Cookie", session.CookieHeader);
        request.Headers.Add(session.AntiforgeryHeader, session.AntiforgeryToken);
        return await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }
}
