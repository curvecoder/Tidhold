using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// get-tidhold.sh checks downloads with the key written inside it, never with the key of the archive it downloads
/// (ADR 0017). That copy must follow the key the releases are signed with, or every installation would fail.
/// </summary>
public sealed partial class ReleaseKeyTests
{
    [Fact]
    public void GetTidhold_WhenItPinsTheReleaseKey_PinsTheShippedPublicKey()
    {
        var deploy = Path.Combine(SolutionDirectory.Path, "deploy");
        var shipped = File.ReadAllText(Path.Combine(deploy, "release-signing.pub")).ReplaceLineEndings("\n").Trim();

        var pinned = PinnedKeyRegex().Match(File.ReadAllText(Path.Combine(deploy, "get-tidhold.sh")).ReplaceLineEndings("\n"));

        pinned.Success.Should().BeTrue("get-tidhold.sh must hold the release key in its release_key variable");
        pinned.Groups["key"].Value.Trim().Should().Be(shipped);
    }

    [GeneratedRegex("^release_key='(?<key>[^']*)'$", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex PinnedKeyRegex();
}
