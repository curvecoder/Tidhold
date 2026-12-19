using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Tests;

public sealed class ForwardedHeadersTests
{
    private const string ProxyAddress = "10.0.0.1";

    private static TidholdServerFactory CreateFactory() => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Tidhold:ReverseProxy:KnownProxies:0"] = ProxyAddress,
        ["Tidhold:RateLimiting:PermitLimit"] = "1",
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
    public async Task RateLimiter_WhenNoProxyIsConfigured_IgnoresForwardedHeaderFromAnyAddress()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:RateLimiting:PermitLimit"] = "1",
        });
        var cancellationToken = TestContext.Current.CancellationToken;

        await factory.Server.SendFromAsync("198.51.100.20", "/", "203.0.113.7", cancellationToken);
        var spoofed = await factory.Server.SendFromAsync("198.51.100.20", "/", "203.0.113.8", cancellationToken);

        spoofed.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests, "with no trusted proxy, a client must not choose its own address");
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

    [Fact]
    public async Task RateLimiter_WhenTwoProxiesAreChainedAndForwardLimitIsTwo_CountsEachClientSeparately()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:ReverseProxy:KnownProxies:0"] = ProxyAddress,
            ["Tidhold:ReverseProxy:KnownProxies:1"] = "10.0.0.2",
            ["Tidhold:ReverseProxy:ForwardLimit"] = "2",
            ["Tidhold:RateLimiting:PermitLimit"] = "1",
        });
        var cancellationToken = TestContext.Current.CancellationToken;

        await factory.Server.SendFromAsync(ProxyAddress, "/", "203.0.113.7, 10.0.0.2", cancellationToken);
        var otherClient = await factory.Server.SendFromAsync(ProxyAddress, "/", "203.0.113.8, 10.0.0.2", cancellationToken);

        otherClient.Response.StatusCode.Should().NotBe(StatusCodes.Status429TooManyRequests);
    }

    [Fact]
    public void Start_WhenForwardLimitIsZero_FailsWithMessageNamingTheSetting()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:ReverseProxy:ForwardLimit"] = "0",
        });

        var start = () => factory.CreateClient();

        start.Should().Throw<OptionsValidationException>().Which.Message.Should().Contain("Tidhold:ReverseProxy:ForwardLimit");
    }

    [Fact]
    public async Task ForwardedHeaders_WhenUntrustedAddressSendsThem_WarnsOnceNamingTheSetting()
    {
        var logs = new CollectingLoggerProvider();
        using var factory = new TidholdServerFactory(configureServices: services => services.AddSingleton<ILoggerProvider>(logs));
        var cancellationToken = TestContext.Current.CancellationToken;

        await factory.Server.SendFromAsync("172.18.0.5", "/", "203.0.113.7", cancellationToken);
        await factory.Server.SendFromAsync("172.18.0.5", "/", "203.0.113.8", cancellationToken);

        logs.Entries.Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("Tidhold:ReverseProxy:KnownProxies", StringComparison.Ordinal))
            .Should().ContainSingle().Which.Message.Should().Contain("172.18.0.5");
    }
}
