using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// The scripts that root runs on the server never read a file of the data folder as root: the service account owns that
/// folder, and could make the file a link to one only root may read, which root would then print.
/// </summary>
public sealed partial class RootScriptReadsTests
{
    [Theory]
    [InlineData("get-tidhold.sh")]
    [InlineData("install.sh")]
    public void Script_WhenItReadsTheDataFolder_ReadsAsTheServiceAccount(string script)
    {
        var text = File.ReadAllText(Path.Combine(SolutionDirectory.Path, "deploy", script)).ReplaceLineEndings("\n");

        RootReadRegex().Matches(text).Select(match => match.Value).Should().BeEmpty();
    }

    [Fact]
    public void SandboxCheck_WhenTheScriptRunsInATerminal_DoesNotHandTheTerminalToTheService()
    {
        // Some terminals, such as the console of a Proxmox container, cannot be opened by the service account. systemd then
        // answers 208 before bubblewrap starts, and the script would take the sandbox for unavailable.
        var text = File.ReadAllText(Path.Combine(SolutionDirectory.Path, "deploy", "get-tidhold.sh")).ReplaceLineEndings("\n");
        var call = text[text.IndexOf("systemd-run --quiet", StringComparison.Ordinal)..];

        call[..call.IndexOf("\n}", StringComparison.Ordinal)].Should().Contain("</dev/null");
    }

    // A read command whose path is in the data folder, unless runuser hands it to the service account on the same line.
    [GeneratedRegex(@"^(?!.*runuser -u tidhold --).*\b(cat|head|tail|sed|grep|awk)\b[^\n]*/var/lib/tidhold\b.*$", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex RootReadRegex();
}
