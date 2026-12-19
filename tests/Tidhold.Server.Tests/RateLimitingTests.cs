using AwesomeAssertions;
using Microsoft.AspNetCore.Http;

namespace Tidhold.Server.Tests;

public sealed class RateLimitingTests
{
    private const string ClientAddress = "203.0.113.7";

    private static TidholdServerFactory CreateFactory() => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Tidhold:RateLimiting:PermitLimit"] = "2",
    });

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

        var lines = await File.ReadAllLinesAsync(factory.SecurityLogPath, cancellationToken);
        lines.Should().ContainSingle().Which.Should().Contain("event=rate-limit-exceeded client=203.0.113.7 path=\"/files\"");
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

        last?.Response.StatusCode.Should().NotBe(StatusCodes.Status429TooManyRequests);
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
    public async Task RateLimiter_WhenHealthIsPolled_NeverRejects()
    {
        using var factory = CreateFactory();
        var cancellationToken = TestContext.Current.CancellationToken;
        HttpContext? last = null;

        for (var i = 0; i < 5; i++)
        {
            last = await factory.Server.SendFromAsync(ClientAddress, "/health/live", cancellationToken: cancellationToken);
        }

        last?.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
    }
}
