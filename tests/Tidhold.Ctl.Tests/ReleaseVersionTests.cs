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
