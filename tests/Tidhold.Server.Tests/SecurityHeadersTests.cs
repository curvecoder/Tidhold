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
}
