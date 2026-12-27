using AwesomeAssertions;
using Tidhold.SecurityScan.DavFuzzing;

namespace Tidhold.SecurityScan.Tests;

public sealed class DavOutcomeClassifierTests
{
    [Fact]
    public void Classify_WhenTheServerAnswers500_ReturnsAHighServerError()
    {
        var kind = DavOutcomeClassifier.Classify(Request("PROPFIND"), DavOutcome.Answered(500), SmallestBodyLimit);

        kind.Should().Be(DavFindingKind.ServerError);
    }

    [Theory]
    [InlineData("COPY", 502)]
    [InlineData("MOVE", 502)]
    [InlineData("PUT", 507)]
    [InlineData("REPORT", 507)]
    [InlineData("LOCK", 503)]
    public void Classify_WhenTheStatusIsOneTheServerGivesOnPurpose_ReturnsNothing(string method, int status)
    {
        var kind = DavOutcomeClassifier.Classify(Request(method), DavOutcome.Answered(status), SmallestBodyLimit);

        kind.Should().BeNull();
    }

    [Fact]
    public void Classify_When503AsksToRetryLater_ReturnsNothing()
    {
        var kind = DavOutcomeClassifier.Classify(Request("PROPFIND"), DavOutcome.Answered(503, retryAfter: true), SmallestBodyLimit);

        kind.Should().BeNull();
    }

    [Theory]
    [InlineData("PROPFIND", 502)]
    [InlineData("GET", 503)]
    [InlineData("PUT", 504)]
    [InlineData("REPORT", 501)]
    public void Classify_WhenAnother5xxComes_ReturnsAnUnexpectedServerStatus(string method, int status)
    {
        var kind = DavOutcomeClassifier.Classify(Request(method), DavOutcome.Answered(status), SmallestBodyLimit);

        kind.Should().Be(DavFindingKind.UnexpectedServerStatus);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(207)]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(413)]
    public void Classify_WhenTheStatusIsBelow500_ReturnsNothing(int status)
    {
        var kind = DavOutcomeClassifier.Classify(Request("PROPFIND"), DavOutcome.Answered(status), SmallestBodyLimit);

        kind.Should().BeNull();
    }

    [Fact]
    public void Classify_WhenTheAnswerHoldsTheCanary_ReturnsACriticalExternalEntityEvenOn200()
    {
        var kind = DavOutcomeClassifier.Classify(Request("REPORT"), DavOutcome.Answered(200, leakedCanary: true), SmallestBodyLimit);

        kind.Should().Be(DavFindingKind.ExternalEntity);
    }

    [Fact]
    public void Classify_WhenNoAnswerComesInTime_ReturnsAHang()
    {
        var kind = DavOutcomeClassifier.Classify(Request("LOCK"), DavOutcome.Timeout(), SmallestBodyLimit);

        kind.Should().Be(DavFindingKind.Hang);
    }

    [Fact]
    public void Classify_WhenTheConnectionIsLostOnABodyWithinTheLimits_ReturnsAHang()
    {
        var kind = DavOutcomeClassifier.Classify(Request("PROPPATCH"), DavOutcome.Lost(), SmallestBodyLimit);

        kind.Should().Be(DavFindingKind.Hang);
    }

    [Fact]
    public void Classify_WhenTheConnectionIsLostOnABodyAboveTheLimit_ReturnsNothing()
    {
        var kind = DavOutcomeClassifier.Classify(Request("PROPPATCH") with { ExceedsLimit = true }, DavOutcome.Lost(), SmallestBodyLimit);

        kind.Should().BeNull();
    }

    [Fact]
    public void Classify_WhenTheConnectionIsLostOnANullCharacterInThePath_ReturnsNothing()
    {
        var request = Request("PROPPATCH") with { Path = "/dav/Documents/notes.txt%00/", Body = new byte[14000] };

        DavOutcomeClassifier.Classify(request, DavOutcome.Lost(), SmallestBodyLimit).Should().BeNull("the server refuses the address and closes, whatever the length of the body");
        DavOutcomeClassifier.Classify(request, DavOutcome.Timeout(), SmallestBodyLimit).Should().Be(DavFindingKind.Hang);
    }

    [Fact]
    public void Classify_WhenTheConnectionIsLostOnABodyAboveTheSmallestLimitOfARoute_ReturnsNothing()
    {
        var request = Request("REPORT") with { Path = "/dav-calendars/%00/", Body = new byte[SmallestBodyLimit + 1] };

        var kind = DavOutcomeClassifier.Classify(request, DavOutcome.Lost(), SmallestBodyLimit);

        kind.Should().BeNull();
    }

    private const int SmallestBodyLimit = 16 * 1024;

    private static DavRequest Request(string method) =>
        new(1, method, "/dav/Documents/", "/dav/{path}", [], ReadOnlyMemory<byte>.Empty, DavCredential.Files, string.Empty, ExceedsLimit: false);
}
