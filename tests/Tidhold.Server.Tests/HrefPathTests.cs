using AwesomeAssertions;
using Tidhold.Server.Dav;

namespace Tidhold.Server.Tests;

public sealed class HrefPathTests
{
    // The first two fail on Linux only when the text goes through Uri, which takes them for file paths.
    [Theory]
    [InlineData("/dav-calendars/1/a%40b.ics", "/dav-calendars/1/a%40b.ics")]
    [InlineData(" /dav/a%20b.txt?x=1 ", "/dav/a%20b.txt")]
    [InlineData("https://cloud.example.org/dav/a%20b.txt", "/dav/a%20b.txt")]
    [InlineData("file:///dav/a.txt", null)]
    [InlineData("a.txt", null)]
    [InlineData("", null)]
    public void Of_WhenAClientSendsAnAddress_KeepsItsPathAsWritten(string href, string? expected) => HrefPath.Of(href).Should().Be(expected);
}
