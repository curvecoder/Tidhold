using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// The interface never turns text into markup: Svelte escapes what it shows, and raw HTML would let a file name, a chat
/// message or a display name run script in another user's session. CodeQL does not read Svelte components, so this scan
/// keeps the rule.
/// </summary>
public sealed partial class InterfaceRawHtmlTests
{
    [Fact]
    public void Interface_WhenItShowsText_NeverInsertsRawHtml()
    {
        var sources = Path.Combine(SolutionDirectory.Path, "web", "src");

        var found = Directory.EnumerateFiles(sources, "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".svelte", StringComparison.Ordinal) || (file.EndsWith(".ts", StringComparison.Ordinal) && !file.EndsWith(".test.ts", StringComparison.Ordinal)))
            .SelectMany(file => RawHtmlRegex().Matches(File.ReadAllText(file)).Select(match => $"{Path.GetRelativePath(sources, file)}: {match.Value}"))
            .ToList();

        found.Should().BeEmpty();
    }

    [GeneratedRegex(@"\{@html\b|\b(innerHTML|outerHTML|insertAdjacentHTML)\b|\beval\s*\(|\bnew\s+Function\s*\(|document\.write\s*\(", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 2000)]
    private static partial Regex RawHtmlRegex();
}
