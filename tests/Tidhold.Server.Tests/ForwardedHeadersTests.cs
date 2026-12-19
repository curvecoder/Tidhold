using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Tests;

public sealed class ForwardedHeadersTests
{
    private const string ProxyAddress = "10.0.0.1";

    private static TidholdServerFactory CreateFactory() => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Tidhold:ReverseProxy:KnownProxies:0"] = ProxyAddress,
        ["Tidhold:RateLimiting:PermitsPerMinute"] = "1",
    });

    [Fact]
    public async Task RateLimiter_WhenTrustedProxyForwardsTwoClients_CountsEachClientSeparately()
    {
        using var factory = CreateFactory();
        var cancellationToken = TestContext.Current.CancellationToken;

        await factory.Server.SendFromAsync(ProxyAddress, "/", "203.0.113.7", cancellationToken);
        var otherClient = await factory.Server.SendFromAsync(ProxyAddress, "/", "203.0.113.8", cancellationToken);

        otherClient.Response.StatusCode.Should().NotBe(StatusCodes.Status429TooManyRequests);
    }

    [Fact]
    public async Task RateLimiter_WhenUnknownAddressSendsForwardedHeader_IgnoresTheHeader()
    {
        using var factory = CreateFactory();
        var cancellationToken = TestContext.Current.CancellationToken;

        await factory.Server.SendFromAsync("198.51.100.20", "/", "203.0.113.7", cancellationToken);
        var spoofed = await factory.Server.SendFromAsync("198.51.100.20", "/", "203.0.113.8", cancellationToken);

        spoofed.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
    }

    [Fact]
    public void Start_WhenKnownProxyIsNotAnAddress_FailsWithMessageNamingTheSetting()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:ReverseProxy:KnownProxies:0"] = "npm.local",
        });

        var start = () => factory.CreateClient();

        start.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain("Tidhold:ReverseProxy:KnownProxies").And.Contain("npm.local");
    }

    [Fact]
    public void Start_WhenKnownNetworkIsNotCidr_FailsWithMessageNamingTheSetting()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:ReverseProxy:KnownNetworks:0"] = "10.0.0.0/33",
        });

        var start = () => factory.CreateClient();

        start.Should().Throw<OptionsValidationException>()
            .Which.Message.Should().Contain("Tidhold:ReverseProxy:KnownNetworks").And.Contain("10.0.0.0/33");
    }
}
