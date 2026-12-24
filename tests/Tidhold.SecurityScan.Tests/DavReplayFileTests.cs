using AwesomeAssertions;
using Tidhold.SecurityScan.DavFuzzing;

namespace Tidhold.SecurityScan.Tests;

public sealed class DavReplayFileTests
{
    private const string Origin = "https://localhost:5001";

    [Fact]
    public void Format_WhenTheRequestUsesAnAppPassword_WritesAVariableInsteadOfTheCredentials()
    {
        var request = Request(DavCredential.Calendars, []);

        var text = DavReplayFile.Format(request, Origin, "dav-500", bodyFile: null);

        text.Should().Contain($"Authorization: {DavReplayFile.CalendarsCredentialVariable}").And.NotContain("Basic ");
    }

    [Fact]
    public void Format_WhenHeadersHoldACookieOrAnAuthorization_RedactsTheirValues()
    {
        var request = Request(DavCredential.None, [new DavHeader("Cookie", "session=secret-cookie"), new DavHeader("authorization", "Basic c2Nhbm5lcjpzZWNyZXQ=")]);

        var text = DavReplayFile.Format(request, Origin, "dav-500", bodyFile: null);

        text.Should().NotContain("secret-cookie").And.NotContain("c2Nhbm5lcjpzZWNyZXQ=").And.Contain("Cookie: [redacted]");
    }

    [Fact]
    public void Format_WhenTheAuthorizationIsBroken_KeepsItSinceItHoldsNoSecret()
    {
        var request = Request(DavCredential.Broken, []) with { BrokenAuthorization = "Basic !!!" };

        var text = DavReplayFile.Format(request, Origin, "dav-500", bodyFile: null);

        text.Should().Contain("Authorization: Basic !!!");
    }

    [Fact]
    public void Format_WhenTheRequestHasABody_SendsTheMethodPathHeadersAndTheBodyFile()
    {
        var request = Request(DavCredential.Files, [new DavHeader("Depth", "1")]) with { Body = new byte[] { 1, 2 } };

        var text = DavReplayFile.Format(request, Origin, "dav-500", bodyFile: "dav-500-001.body");

        text.Should().Contain("@origin = https://localhost:5001")
            .And.Contain("PROPFIND {{origin}}/dav/%2e%2e/x")
            .And.Contain("Depth: 1")
            .And.Contain("< ./dav-500-001.body");
    }

    private static DavRequest Request(DavCredential credential, IReadOnlyList<DavHeader> headers) =>
        new(7, "PROPFIND", "/dav/%2e%2e/x", "/dav/{path}", headers, ReadOnlyMemory<byte>.Empty, credential, string.Empty, ExceedsLimit: false);
}
