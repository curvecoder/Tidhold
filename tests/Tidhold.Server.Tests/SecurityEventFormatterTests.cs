using System.Net;
using AwesomeAssertions;
using Tidhold.Server.Security;

namespace Tidhold.Server.Tests;

public sealed class SecurityEventFormatterTests
{
    private const int MaximumPathLength = 256;

    private static readonly DateTimeOffset Timestamp = new(2026, 12, 19, 8, 30, 5, 123, TimeSpan.Zero);

    [Fact]
    public void Format_WhenEventHasClientAndPath_WritesStableLine()
    {
        var securityEvent = new SecurityEvent(SecurityEventKind.RateLimitExceeded, IPAddress.Parse("203.0.113.7"), "/files");

        var line = SecurityEventFormatter.Format(securityEvent, Timestamp, MaximumPathLength);

        line.Should().Be("2026-12-19T08:30:05.123Z event=rate-limit-exceeded client=203.0.113.7 path=\"/files\"");
    }

    [Fact]
    public void Format_WhenTheEventCarriesFields_AppendsThemQuotedAndEncoded()
    {
        var securityEvent = new SecurityEvent(
            SecurityEventKind.SettingChanged,
            IPAddress.Parse("203.0.113.7"),
            "/api/admin/settings/Tidhold:RateLimiting:PermitLimit",
            [new("by", "root"), new("old", "300"), new("new", "a \"b\"\nevent=x")]);

        var line = SecurityEventFormatter.Format(securityEvent, Timestamp, MaximumPathLength);

        line.Should().Be("2026-12-19T08:30:05.123Z event=setting-changed client=203.0.113.7 path=\"/api/admin/settings/Tidhold:RateLimiting:PermitLimit\" by=\"root\" old=\"300\" new=\"a%20%22b%22%0Aevent=x\"");
    }

    [Fact]
    public void Format_WhenClientAddressIsUnknown_WritesDash()
    {
        var securityEvent = new SecurityEvent(SecurityEventKind.RateLimitExceeded, ClientAddress: null, "/");

        var line = SecurityEventFormatter.Format(securityEvent, Timestamp, MaximumPathLength);

        line.Should().Contain("client=- ");
    }

    [Fact]
    public void Format_WhenPathCarriesLineBreakAndFakeClient_KeepsOneLineWithTheRealClient()
    {
        var injected = "/x\"\nevent=rate-limit-exceeded client=192.0.2.1 path=\"/";
        var securityEvent = new SecurityEvent(SecurityEventKind.RateLimitExceeded, IPAddress.Parse("203.0.113.7"), injected);

        var line = SecurityEventFormatter.Format(securityEvent, Timestamp, MaximumPathLength);

        line.Should().NotContain("\n").And.NotContain("\r");
        line.Split(" client=").Should().HaveCount(2, "a forged client field must not appear in the line");
        line.Should().Contain("client=203.0.113.7 ");
    }

    [Fact]
    public void Format_WhenClientIsIpv4MappedIpv6_WritesIpv4()
    {
        var securityEvent = new SecurityEvent(SecurityEventKind.RateLimitExceeded, IPAddress.Parse("::ffff:203.0.113.7"), "/");

        var line = SecurityEventFormatter.Format(securityEvent, Timestamp, MaximumPathLength);

        line.Should().Contain("client=203.0.113.7 ");
    }

    [Fact]
    public void Format_WhenPathIsLongerThanMaximum_TruncatesIt()
    {
        var securityEvent = new SecurityEvent(SecurityEventKind.RateLimitExceeded, IPAddress.Parse("203.0.113.7"), "/abcdefgh");

        var line = SecurityEventFormatter.Format(securityEvent, Timestamp, maximumPathLength: 4);

        line.Should().EndWith("path=\"/abc\"");
    }

    [Fact]
    public void Format_WhenEncodedPathExceedsMaximum_CutsItWithoutSplittingAnEncodedByte()
    {
        var securityEvent = new SecurityEvent(SecurityEventKind.RateLimitExceeded, IPAddress.Parse("203.0.113.7"), "/" + new string('\u20AC', 200));

        var line = SecurityEventFormatter.Format(securityEvent, Timestamp, maximumPathLength: 20);

        var path = line[(line.IndexOf("path=\"", StringComparison.Ordinal) + 6)..^1];
        path.Length.Should().BeLessThanOrEqualTo(20, "the maximum applies to the written line, after encoding");
        path.Should().MatchRegex("^/(%[0-9A-F]{2})*$");
    }
}
