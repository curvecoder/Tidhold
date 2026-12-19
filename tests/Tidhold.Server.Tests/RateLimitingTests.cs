using AwesomeAssertions;
using Microsoft.AspNetCore.Http;

namespace Tidhold.Server.Tests;

public sealed class RateLimitingTests
{
    private const string ClientAddress = "203.0.113.7";

    private static TidholdServerFactory CreateFactory() => new(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Tidhold:RateLimiting:PermitsPerMinute"] = "2",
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
