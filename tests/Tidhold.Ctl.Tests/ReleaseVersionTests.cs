using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

public sealed class ReleaseVersionTests
{
    [Theory]
    [InlineData("1.0.0")]
    [InlineData("2.3.4-preview.0.5")]
    [InlineData("1.0.0+abc123")]
    public void TryParse_WhenTheTextIsAVersion_ReturnsIt(string text)
    {
        (ReleaseVersion.TryParse(text)?.Value).Should().Be(text);
    }

    [Theory]
    [InlineData("1.0.0", "1.0.1")]
    [InlineData("1.9.0", "1.10.0")]
    [InlineData("1.0.0-preview.2", "1.0.0")]
    [InlineData("1.0.0-preview.2", "1.0.0-preview.10")]
    [InlineData("1.0.0-alpha", "1.0.0-alpha.1")]
    [InlineData("1.0.0-alpha.9", "1.0.0-beta")]
    [InlineData("0.9.9", "1.0.0-alpha")]
    public void IsOlderThan_WhenTheFirstComesBeforeTheSecond_ReturnsTrueOnlyThatWay(string older, string newer)
    {
        var (first, second) = (ReleaseVersion.TryParse(older), ReleaseVersion.TryParse(newer));

        (first?.IsOlderThan(second)).Should().BeTrue();
        (second?.IsOlderThan(first)).Should().BeFalse();
    }

    [Theory]
    [InlineData("1.0.0", "1.0.0")]
    [InlineData("1.0.0+abc", "1.0.0+def")]
    public void IsOlderThan_WhenTheVersionsRankTheSame_ReturnsFalse(string left, string right)
    {
        (ReleaseVersion.TryParse(left)?.IsOlderThan(ReleaseVersion.TryParse(right))).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v1.0.0")]
    [InlineData("1.0/../2")]
    [InlineData("1..0")]
    [InlineData("1.0.0 ")]
    [InlineData("1\\0")]
    public void TryParse_WhenTheTextCouldNameAnotherFolder_ReturnsNull(string? text)
    {
        ReleaseVersion.TryParse(text).Should().BeNull();
    }
}
