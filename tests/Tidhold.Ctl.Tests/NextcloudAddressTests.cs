using AwesomeAssertions;
using Tidhold.Ctl.Nextcloud;

namespace Tidhold.Ctl.Tests;

public sealed class NextcloudAddressTests
{
    [Theory]
    [InlineData("https://cloud.example.org", false, "https://cloud.example.org/")]
    [InlineData("https://cloud.example.org/nextcloud", false, "https://cloud.example.org/nextcloud/")]
    [InlineData("http://192.168.1.20/", true, "http://192.168.1.20/")]
    public void Parse_WhenTheAddressIsAWebAddress_ReturnsItEndingWithASlash(string text, bool allowHttp, string expected)
    {
        var (address, error) = NextcloudAddress.Parse(text, allowHttp);

        error.Should().BeNull();
        address.Should().Be(new Uri(expected));
    }

    [Theory]
    [InlineData("http://192.168.1.20", false, "--allow-http")]
    [InlineData("ftp://cloud.example.org", true, "https")]
    [InlineData("cloud.example.org", false, "https")]
    [InlineData("https://ana:secret@cloud.example.org", false, "password")]
    [InlineData("https://cloud.example.org/?page=1", false, "query")]
    public void Parse_WhenTheAddressCannotBeUsed_SaysWhy(string text, bool allowHttp, string reason)
    {
        var (address, error) = NextcloudAddress.Parse(text, allowHttp);

        address.Should().BeNull();
        error.Should().Contain(reason);
    }
}
