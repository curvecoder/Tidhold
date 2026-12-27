using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// Every relative link of the documentation leads to a file of the repository. The guides link each other, their French
/// copies and the screenshots, and a renamed page or image would otherwise only show as a broken link on GitHub.
/// </summary>
public sealed partial class DocumentationLinksTests
{
    private const string FenceMarker = "```";

    private static string Root => SolutionDirectory.Path;

    [Fact]
    public void MarkdownFiles_WhenRelativeLinksAreFollowed_LeadToExistingFiles()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Root, "*.md", SearchOption.TopDirectoryOnly))
            .Where(file => !string.Equals(Path.GetFileName(file), "CLAUDE.md", StringComparison.Ordinal)); // Local instructions of the agent, ignored by Git.

        var broken = files.SelectMany(BrokenLinks).ToList();

        broken.Count.Should().Be(0, "every relative link names a file of the repository. Broken ({0}):{1}{2}", broken.Count, Environment.NewLine, string.Join(Environment.NewLine, broken));
    }

    [Fact]
    public void MarkdownFiles_WhenAPageExistsInBothLanguages_LinkToTheOtherOneUnderTheTitle()
    {
        // GitHub opens the English page first: a French reader must find the other one at once, and the reverse.
        var english = Directory.EnumerateFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Root, "*.md", SearchOption.TopDirectoryOnly))
            .Where(file => !file.EndsWith(".fr.md", StringComparison.Ordinal) && File.Exists(Path.ChangeExtension(file, ".fr.md")))
            .ToList();

        var missing = english
            .SelectMany(file => new[] { (Page: file, Label: "Version française", Other: Path.ChangeExtension(file, ".fr.md")), (Page: Path.ChangeExtension(file, ".fr.md"), Label: "English version", Other: file) })
            .Where(pair => !File.ReadLines(pair.Page).Skip(1).Take(2).Any(line => line.Contains($"[{pair.Label}]({Path.GetFileName(pair.Other)})", StringComparison.Ordinal)))
            .Select(pair => Path.GetRelativePath(Root, pair.Page))
            .ToList();

        english.Should().NotBeEmpty();
        missing.Should().BeEmpty();
    }

    [Theory]
    [InlineData("See [the guide](user-guide.md).", "user-guide.md")]
    [InlineData("![Files](images/screens/files.en.png)", "images/screens/files.en.png")]
    [InlineData("[Back](../README.md#install)", "../README.md#install")]
    [InlineData("<a href=\"fr/index.md\">Français</a>", "fr/index.md")]
    public void LinkRegex_WhenALineHasALink_FindsItsTarget(string line, string expected)
    {
        var targets = LinkTargets(line);

        targets.Should().Equal(expected);
    }

    private static IEnumerable<string> BrokenLinks(string file)
    {
        var lines = File.ReadAllLines(file);
        var inFence = false;
        for (var index = 0; index < lines.Length; index++)
        {
            if (lines[index].TrimStart().StartsWith(FenceMarker, StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                continue;
            }

            foreach (var target in LinkTargets(lines[index]).Where(IsRelative))
            {
                var path = Uri.UnescapeDataString(target.Split('#')[0]);
                if (path.Length > 0 && !Exists(Path.Combine(Path.GetDirectoryName(file) ?? Root, path)))
                {
                    yield return $"{Path.GetRelativePath(Root, file)}:{index + 1}: {target}";
                }
            }
        }
    }

    private static List<string> LinkTargets(string line) =>
        [.. MarkdownLink().Matches(line).Concat(HtmlLink().Matches(line)).Select(match => match.Groups["target"].Value)];

    // Web addresses, mail links and anchors of the same page are outside the repository.
    private static bool IsRelative(string target) =>
        !target.StartsWith('#') && !target.Contains("://", StringComparison.Ordinal) && !target.StartsWith("mailto:", StringComparison.Ordinal);

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)(\s+""[^""]*"")?\)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MarkdownLink();

    [GeneratedRegex(@"<a\s+href=""(?<target>[^""]+)""", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HtmlLink();
}
