using AwesomeAssertions;

namespace Tidhold.Server.Tests;

public sealed class SecurityHeadersTests
{
    [Theory]
    [InlineData("Content-Security-Policy", "default-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'; object-src 'none'")]
    [InlineData("X-Content-Type-Options", "nosniff")]
    [InlineData("Referrer-Policy", "no-referrer")]
    [InlineData("X-Frame-Options", "DENY")]
    [InlineData("Cross-Origin-Opener-Policy", "same-origin")]
    public async Task Response_WhenAnyRouteIsServed_CarriesSecurityHeader(string header, string expectedValue)
    {
        using var factory = new TidholdServerFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken);

        response.Headers.TryGetValues(header, out var values).Should().BeTrue($"{header} must be sent");
        values.Should().ContainSingle().Which.Should().Be(expectedValue);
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
