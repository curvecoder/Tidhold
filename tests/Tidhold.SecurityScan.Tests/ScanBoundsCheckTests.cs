using System.Net.Http.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Tidhold.SecurityScan.Seeding;

namespace Tidhold.SecurityScan.Tests;

public sealed class ScanBoundsCheckTests : IAsyncLifetime
{
    private readonly ScanTargetFactory _factory = new();
    private HttpClient? _client;

    private HttpClient Client => _client ?? throw new InvalidOperationException("The client is created by InitializeAsync.");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, BaseAddress = new Uri("https://localhost") });
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task FindProblem_WhenTheSessionStillWorks_ReturnsNothing()
    {
        var session = await SeedAsync();

        var problem = await new ScanBoundsCheck(Client).FindProblemAsync(session.CookieHeader, _factory.DataDirectory, Token);

        problem.Should().BeNull();
    }

    [Fact]
    public async Task FindProblem_WhenTheSessionEnded_SaysTheScansTestedNothing()
    {
        var session = await SeedAsync();
        // Signing out only drops the cookie in the browser. Ending every session renews the security stamp, as a scan would.
        (await SendWithSessionAsync(session, HttpMethod.Post, "/api/account/sign-out-everywhere", content: null)).EnsureSuccessStatusCode().Dispose();

        var problem = await new ScanBoundsCheck(Client).FindProblemAsync(session.CookieHeader, _factory.DataDirectory, Token);

        problem.Should().Contain("session no longer works");
    }

    [Fact]
    public async Task FindProblem_WhenALocationPointsOutsideTheDataFolder_NamesIt()
    {
        var session = await SeedAsync();
        var outside = Directory.CreateTempSubdirectory("tidhold-scan-outside-");
        try
        {
            using var body = JsonContent.Create(new { name = "Outside", rootPath = outside.FullName });
            (await SendWithSessionAsync(session, HttpMethod.Post, "/api/admin/storage-locations", body)).EnsureSuccessStatusCode().Dispose();

            var problem = await new ScanBoundsCheck(Client).FindProblemAsync(session.CookieHeader, _factory.DataDirectory, Token);

            problem.Should().Contain(outside.FullName);
        }
        finally
        {
            outside.Delete(recursive: true);
        }
    }

    public ValueTask DisposeAsync()
    {
        _client?.Dispose();
        return _factory.DisposeAsync();
    }

    private async Task<ScanSession> SeedAsync()
    {
        var setupCode = await File.ReadAllTextAsync(Path.Combine(_factory.DataDirectory, "setup-code"), Token);
        return await new InstanceSeeder(Client, TimeProvider.System).SeedAsync(setupCode.Trim(), Token);
    }

    private async Task<HttpResponseMessage> SendWithSessionAsync(ScanSession session, HttpMethod method, string path, HttpContent? content)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        request.Headers.Add("Cookie", session.CookieHeader);
        request.Headers.Add(session.AntiforgeryHeader, session.AntiforgeryToken);
        return await Client.SendAsync(request, Token);
    }
}
