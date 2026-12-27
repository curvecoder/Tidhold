using System.Threading.RateLimiting;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Tidhold.Server.Tests;

public sealed class RateLimitingTests
{
    private const string ClientAddress = "203.0.113.7";

    private static TidholdServerFactory CreateFactory() => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Tidhold:RateLimiting:PermitLimit"] = "2",
    });

    [Fact]
    public async Task RequestLimiter_WhenTheServerStops_IsDisposed()
    {
        var factory = CreateFactory();
        var limiter = factory.Services.GetRequiredService<PartitionedRateLimiter<HttpContext>>();

        await factory.DisposeAsync();
        var acquire = () => limiter.AttemptAcquire(new DefaultHttpContext());

        // A limiter left running keeps its timer, and the timer keeps the whole stopped server in memory.
        acquire.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public async Task RateLimiter_WhenClientExceedsLimit_ReturnsTooManyRequestsWithRetryAfter()
    {
        using var factory = CreateFactory();
        var cancellationToken = TestContext.Current.CancellationToken;

        await factory.Server.SendFromAsync(ClientAddress, "/", cancellationToken: cancellationToken);
        await factory.Server.SendFromAsync(ClientAddress, "/", cancellationToken: cancellationToken);
        var rejected = await factory.Server.SendFromAsync(ClientAddress, "/", cancellationToken: cancellationToken);

        rejected.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        rejected.Response.Headers.RetryAfter.ToString().Should().Be("60");
    }

    [Fact]
    public async Task RateLimiter_WhenClientIsRejected_WritesSecurityEventNamingTheClient()
    {
        using var factory = CreateFactory();
        var cancellationToken = TestContext.Current.CancellationToken;

        for (var i = 0; i < 3; i++)
        {
            await factory.Server.SendFromAsync(ClientAddress, "/files", cancellationToken: cancellationToken);
        }

        var lines = await factory.StopAndReadSecurityLogAsync(cancellationToken);
        lines.Should().ContainSingle().Which.Should().Contain("event=rate-limit-exceeded client=203.0.113.7 path=\"/files\"");
    }

    [Theory]
    [InlineData("en", "Too many requests")]
    [InlineData("fr", "Trop de requêtes")]
    public async Task RateLimiter_WhenABrowserIsRejected_ExplainsTheWaitInItsLanguage(string language, string title)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,*/*;q=0.8");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        var cancellationToken = TestContext.Current.CancellationToken;
        for (var request = 0; request < 2; request++)
        {
            (await client.GetAsync(new Uri("/", UriKind.Relative), cancellationToken)).Dispose();
        }

        using var rejected = await client.GetAsync(new Uri("/", UriKind.Relative), cancellationToken);
        var body = await rejected.Content.ReadAsStringAsync(cancellationToken);

        rejected.StatusCode.Should().Be(System.Net.HttpStatusCode.TooManyRequests);
        (rejected.Content.Headers.ContentType?.MediaType).Should().Be("text/html");
        (rejected.Headers.CacheControl?.NoStore).Should().BeTrue();
        System.Net.WebUtility.HtmlDecode(body).Should().Contain(title);
    }

    [Theory]
    [InlineData("/api/account/me")]
    [InlineData("/dav/")]
    public async Task RateLimiter_WhenAProgramIsRejected_SendsNoPage(string path)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        var cancellationToken = TestContext.Current.CancellationToken;
        for (var request = 0; request < 2; request++)
        {
            (await client.GetAsync(new Uri(path, UriKind.Relative), cancellationToken)).Dispose();
        }

        using var rejected = await client.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);

        rejected.StatusCode.Should().Be(System.Net.HttpStatusCode.TooManyRequests);
        (rejected.Content.Headers.ContentType?.MediaType).Should().NotBe("text/html");
    }

    [Fact]
    public async Task RateLimiter_WhenWindowIsConfigured_SendsItAsRetryAfter()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:RateLimiting:PermitLimit"] = "1",
            ["Tidhold:RateLimiting:Window"] = "00:00:30",
        });
        var cancellationToken = TestContext.Current.CancellationToken;

        await factory.Server.SendFromAsync(ClientAddress, "/", cancellationToken: cancellationToken);
        var rejected = await factory.Server.SendFromAsync(ClientAddress, "/", cancellationToken: cancellationToken);

        rejected.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        rejected.Response.Headers.RetryAfter.ToString().Should().Be("30");
    }

    [Fact]
    public async Task RateLimiter_WhenPathIsConfiguredAsExempt_NeverRejects()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:RateLimiting:PermitLimit"] = "1",
            ["Tidhold:RateLimiting:ExemptPaths:0"] = "/status",
        });
        var cancellationToken = TestContext.Current.CancellationToken;
        HttpContext? last = null;

        for (var i = 0; i < 3; i++)
        {
            last = await factory.Server.SendFromAsync(ClientAddress, "/status/disk", cancellationToken: cancellationToken);
        }

        (last?.Response.StatusCode).Should().NotBe(StatusCodes.Status429TooManyRequests);
    }

    [Theory]
    [InlineData("Tidhold:RateLimiting:PermitLimit", "0")]
    [InlineData("Tidhold:RateLimiting:Window", "00:00:00")]
    public void Start_WhenLimitSettingIsNotPositive_FailsWithMessageNamingTheSetting(string key, string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { [key] = value });

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain(key);
    }

    [Fact]
    public async Task RateLimiter_WhenHealthIsPolledBeyondLimit_RejectsLikeAnyPath()
    {
        using var factory = CreateFactory();
        var cancellationToken = TestContext.Current.CancellationToken;
        HttpContext? last = null;

        for (var i = 0; i < 3; i++)
        {
            last = await factory.Server.SendFromAsync(ClientAddress, "/health/ready", cancellationToken: cancellationToken);
        }

        (last?.Response.StatusCode).Should().Be(StatusCodes.Status429TooManyRequests, "an Internet client must not poll the readiness probe without limit");
    }

    [Fact]
    public async Task RateLimiter_WhenClientKeepsBeingRejected_WritesOneEventPerInterval()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:RateLimiting:PermitLimit"] = "1",
        });
        var cancellationToken = TestContext.Current.CancellationToken;

        await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(_ => factory.Server.SendFromAsync(ClientAddress, "/files", cancellationToken: cancellationToken)));

        var lines = await factory.StopAndReadSecurityLogAsync(cancellationToken);
        lines.Should().ContainSingle("a flood of refused requests must not fill the disk");
    }

    [Fact]
    public async Task RateLimiter_WhenIpv6ClientRotatesAddressesInItsPrefix_CountsThemAsOneClient()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:RateLimiting:PermitLimit"] = "1",
        });
        var cancellationToken = TestContext.Current.CancellationToken;

        await factory.Server.SendFromAsync("2001:db8:1:2::1", "/", cancellationToken: cancellationToken);
        var rotated = await factory.Server.SendFromAsync("2001:db8:1:2:ffff::9", "/", cancellationToken: cancellationToken);
        var otherNetwork = await factory.Server.SendFromAsync("2001:db8:1:3::1", "/", cancellationToken: cancellationToken);

        rotated.Response.StatusCode.Should().Be(StatusCodes.Status429TooManyRequests);
        otherNetwork.Response.StatusCode.Should().NotBe(StatusCodes.Status429TooManyRequests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("/")]
    [InlineData("health")]
    public void Start_WhenExemptPathWouldExemptEverythingOrIsRelative_FailsWithMessageNamingTheSetting(string exemptPath)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:RateLimiting:ExemptPaths:0"] = exemptPath,
        });

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain("Tidhold:RateLimiting:ExemptPaths");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("129")]
    public void Start_WhenIpv6PrefixLengthIsOutOfRange_FailsWithMessageNamingTheSetting(string value)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:RateLimiting:Ipv6PrefixLength"] = value,
        });

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain("Tidhold:RateLimiting:Ipv6PrefixLength");
    }
}
