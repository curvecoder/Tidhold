using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Tidhold.SecurityScan.Seeding;

namespace Tidhold.SecurityScan.Tests;

public sealed class InstanceSeederTests : IAsyncLifetime
{
    private readonly ScanTargetFactory _factory = new();
    private HttpClient? _client;

    private HttpClient Client => _client ?? throw new InvalidOperationException("The client is created by InitializeAsync.");

    public ValueTask InitializeAsync()
    {
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false, BaseAddress = new Uri("https://localhost") });
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Seed_WhenTheInstanceIsNew_OpensAnAdministratorSessionWithTwoFactors()
    {
        var session = await SeedAsync();

        using var response = await SendWithSessionAsync(session, "/api/admin/users");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Seed_WhenTheInstanceIsNew_CreatesAPublicLinkAnyoneCanOpen()
    {
        var session = await SeedAsync();

        using var response = await Client.GetAsync(new Uri(session.PublicLinkPath, UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Seed_WhenTheInstanceIsNew_ReturnsTheApiDocument()
    {
        var session = await SeedAsync();

        JsonDocument.Parse(session.ApiDocument).RootElement.GetProperty("paths").EnumerateObject().Should().NotBeEmpty();
    }

    public ValueTask DisposeAsync()
    {
        _client?.Dispose();
        return _factory.DisposeAsync();
    }

    private async Task<ScanSession> SeedAsync()
    {
        var setupCode = await File.ReadAllTextAsync(Path.Combine(_factory.DataDirectory, "setup-code"), TestContext.Current.CancellationToken);
        return await new InstanceSeeder(Client, TimeProvider.System).SeedAsync(setupCode.Trim(), TestContext.Current.CancellationToken);
    }

    private async Task<HttpResponseMessage> SendWithSessionAsync(ScanSession session, string path)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Add("Cookie", session.CookieHeader);
        request.Headers.Add(session.AntiforgeryHeader, session.AntiforgeryToken);
        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
