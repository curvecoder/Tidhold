using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Tidhold.Server.Tests;

public sealed class SecurityHeadersTests
{
    [Theory]
    [InlineData("Content-Security-Policy", "default-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'; object-src 'none'")]
    [InlineData("X-Content-Type-Options", "nosniff")]
    [InlineData("Referrer-Policy", "no-referrer")]
    [InlineData("X-Frame-Options", "DENY")]
    [InlineData("Cross-Origin-Opener-Policy", "same-origin")]
    [InlineData("Cross-Origin-Resource-Policy", "same-origin")]
    [InlineData("Cross-Origin-Embedder-Policy", "require-corp")]
    [InlineData("Permissions-Policy", "camera=(), microphone=(), geolocation=(), payment=(), usb=(), serial=(), bluetooth=()")]
    public async Task Response_WhenAnyRouteIsServed_CarriesSecurityHeader(string header, string expectedValue)
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        response.Headers.TryGetValues(header, out var values).Should().BeTrue($"{header} must be sent");
        values.Should().ContainSingle().Which.Should().Be(expectedValue);
    }

    [Fact]
    public async Task ContentSecurityPolicy_WhenTheInterfaceIsServed_AllowsItsOwnWorkerAndManifestOnly()
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/", UriKind.Relative), TestContext.Current.CancellationToken);

        var directives = response.Headers.GetValues("Content-Security-Policy").Should().ContainSingle().Subject
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

        // worker-src and manifest-src fall back to default-src: the installable app (ADR 0035) needs no directive of its own.
        directives.Should().Contain("default-src 'self'");
        directives.Should().NotContain(directive => directive.StartsWith("worker-src", StringComparison.Ordinal)
            || directive.StartsWith("manifest-src", StringComparison.Ordinal)
            || directive.StartsWith("script-src", StringComparison.Ordinal)
            || directive.StartsWith("child-src", StringComparison.Ordinal));
        directives.Should().NotContain(directive => directive.Contains("unsafe-", StringComparison.Ordinal), "no inline or evaluated script may run");
    }

    [Fact]
    public async Task Response_WhenAnApiRouteAnswers_AsksNotToStoreIt()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("ana");
        var session = await ApiSession.StartAsync(factory, TestContext.Current.CancellationToken);
        (await session.SignInAsync("ana", AccountSeeder.Password, TestContext.Current.CancellationToken)).Dispose();

        using var response = await session.Client.GetAsync(new Uri("/api/account/groups", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        (response.Headers.CacheControl?.NoStore ?? false).Should().BeTrue("API answers hold private data that no browser or proxy may keep");
    }

    [Fact]
    public void Configuration_WhenShipped_LimitsKestrelToCurrentTlsVersions()
    {
        using var factory = new TidholdServerFactory();

        var protocols = factory.Services.GetRequiredService<IConfiguration>().GetSection("Kestrel:EndpointDefaults:SslProtocols").Get<string[]>();

        protocols.Should().BeEquivalentTo(["Tls12", "Tls13"], "TLS 1.0 and 1.1 are broken, and the operating system may still offer them");
    }

    [Fact]
    public async Task Response_WhenHeaderIsConfigured_SendsConfiguredValue()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:SecurityHeaders:Referrer-Policy"] = "same-origin",
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        response.Headers.GetValues("Referrer-Policy").Should().ContainSingle().Which.Should().Be("same-origin");
    }

    [Fact]
    public async Task Response_WhenHeaderIsConfiguredEmpty_OmitsIt()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:SecurityHeaders:X-Frame-Options"] = string.Empty,
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        response.Headers.Contains("X-Frame-Options").Should().BeFalse();
    }

    [Fact]
    public async Task Response_WhenExtraHeaderIsConfigured_SendsIt()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:SecurityHeaders:Permissions-Policy"] = "camera=()",
        });
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        response.Headers.GetValues("Permissions-Policy").Should().ContainSingle().Which.Should().Be("camera=()");
    }
}
