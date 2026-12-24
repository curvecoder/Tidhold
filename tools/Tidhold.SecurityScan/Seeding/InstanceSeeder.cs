using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OtpNet;

namespace Tidhold.SecurityScan.Seeding;

/// <summary>
/// Sets a new test instance up the way its first administrator would (ADR 0014): creates the account from the setup code,
/// turns the authenticator app on, which makes the session a two-factor one, and adds a folder, a file, a share and a public
/// link so that the scanners find something to attack.
/// </summary>
internal sealed class InstanceSeeder(HttpClient client, TimeProvider time)
{
    public const string AntiforgeryHeader = "X-XSRF-TOKEN";
    public const string UserName = "scanner";
    public const string Folder = "Documents";
    public const string File = Folder + "/notes.txt";

    private readonly Dictionary<string, string> _cookies = new(StringComparer.Ordinal);
    private string _antiforgeryToken = string.Empty;

    public async Task<ScanSession> SeedAsync(string setupCode, CancellationToken cancellationToken)
    {
        var password = await CreateAdministratorAsync(setupCode, cancellationToken).ConfigureAwait(false);
        var publicLink = await AddContentAsync(cancellationToken).ConfigureAwait(false);
        using var document = await SendAsync(HttpMethod.Get, "/api/admin/openapi.json", content: null, cancellationToken).ConfigureAwait(false);
        var apiDocument = await document.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        return new ScanSession(CookieHeader(), AntiforgeryHeader, _antiforgeryToken, publicLink, apiDocument, password);
    }

    private async Task<string> CreateAdministratorAsync(string setupCode, CancellationToken cancellationToken)
    {
        // Random for each run: the instance is thrown away, and only the WebDAV fuzzer needs the password again, to create its
        // app passwords.
        var password = $"Scan-{RandomNumberGenerator.GetHexString(32, lowercase: true)}-7Q";
        await RefreshStateAsync(cancellationToken).ConfigureAwait(false);
        (await SendJsonAsync(HttpMethod.Post, "/api/setup", new { setupCode, userName = UserName, displayName = "Security scan", password }, cancellationToken)
            .ConfigureAwait(false)).Dispose();
        await RefreshStateAsync(cancellationToken).ConfigureAwait(false);

        var key = await ReadJsonAsync(HttpMethod.Post, "/api/account/authenticator/key", body: null, cancellationToken).ConfigureAwait(false);
        var sharedKey = (key.GetProperty("sharedKey").GetString() ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        var code = new Totp(Base32Encoding.ToBytes(sharedKey)).ComputeTotp(time.GetUtcNow().UtcDateTime);
        (await SendJsonAsync(HttpMethod.Post, "/api/account/authenticator/enable", new { currentPassword = password, code }, cancellationToken)
            .ConfigureAwait(false)).Dispose();
        await RefreshStateAsync(cancellationToken).ConfigureAwait(false);
        return password;
    }

    private async Task<string> AddContentAsync(CancellationToken cancellationToken)
    {
        (await SendJsonAsync(HttpMethod.Post, "/api/files/folders", new { path = Folder }, cancellationToken).ConfigureAwait(false)).Dispose();
        using var text = new ByteArrayContent(Encoding.UTF8.GetBytes("A file for the security scan."));
        (await SendAsync(HttpMethod.Put, $"/api/files/content?path={Uri.EscapeDataString(File)}", text, cancellationToken).ConfigureAwait(false)).Dispose();
        (await SendJsonAsync(HttpMethod.Post, "/api/shares", new { path = Folder }, cancellationToken).ConfigureAwait(false)).Dispose();

        var link = await ReadJsonAsync(
            HttpMethod.Post,
            "/api/links",
            new { path = File, expiresAt = time.GetUtcNow().AddDays(1), password = (string?)null, downloadLimit = (int?)null },
            cancellationToken).ConfigureAwait(false);
        return $"/s/{Uri.EscapeDataString(link.GetProperty("token").GetString() ?? string.Empty)}";
    }

    private async Task RefreshStateAsync(CancellationToken cancellationToken)
    {
        var state = await ReadJsonAsync(HttpMethod.Get, "/api/auth/state", body: null, cancellationToken).ConfigureAwait(false);
        _antiforgeryToken = state.GetProperty("antiforgeryToken").GetString() ?? string.Empty;
    }

    private async Task<JsonElement> ReadJsonAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendJsonAsync(method, path, body, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendJsonAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var content = body is null ? null : JsonContent.Create(body);
        return await SendAsync(method, path, content, cancellationToken).ConfigureAwait(false);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        if (_cookies.Count > 0)
        {
            request.Headers.Add("Cookie", CookieHeader());
        }

        if (_antiforgeryToken.Length > 0)
        {
            request.Headers.Add(AntiforgeryHeader, _antiforgeryToken);
        }

        var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        KeepCookies(response);
        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        using (response)
        {
            var answer = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new SeedingException($"{method} {path} answered {(int)response.StatusCode}: {answer}");
        }
    }

    // The scanners send these cookies as one header, so the seeder keeps them itself instead of using a cookie container.
    private void KeepCookies(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            return;
        }

        foreach (var pair in values.Select(value => value.Split(';', 2)[0].Split('=', 2)).Where(pair => pair.Length == 2))
        {
            if (pair[1].Length == 0)
            {
                _cookies.Remove(pair[0]);
            }
            else
            {
                _cookies[pair[0]] = pair[1];
            }
        }
    }

    private string CookieHeader() => string.Join("; ", _cookies.Select(cookie => $"{cookie.Key}={cookie.Value}"));
}
