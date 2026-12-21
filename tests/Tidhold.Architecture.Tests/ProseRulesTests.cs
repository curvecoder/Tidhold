using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// Written texts never join two sentences with a semicolon (charter Rule 6): two ideas are two sentences, a sentence with a
/// conjunction, or a list. A semicolon stays where it is syntax, so code blocks, code spans and code are out of scope.
/// </summary>
public sealed partial class ProseRulesTests
{
    private const string FenceMarker = "```";
    private const string RawStringMarker = "\"\"\"";

    private static readonly string[] BuildOutputFolders = ["node_modules", "obj", "bin", "wwwroot", "Migrations", "TestResults"];

    private static string Root => SolutionDirectory.Path;

    [Fact]
    public void MarkdownFiles_WhenProseIsRead_JoinNoSentencesWithASemicolon()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root, "docs"), "*.md", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Root, "*.md", SearchOption.TopDirectoryOnly))
            .Where(file => !string.Equals(Path.GetFileName(file), "CLAUDE.md", StringComparison.Ordinal)); // Local instructions of the agent, ignored by Git.

        var offenders = files.SelectMany(MarkdownOffenders).ToList();

        AssertNone(offenders, "a semicolon between two sentences is written as a full stop, a conjunction or a list");
    }

    [Fact]
    public void LocaleFiles_WhenValuesAreRead_JoinNoSentencesWithASemicolon()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root, "web", "src", "locales"), "*.json");

        var offenders = files.SelectMany(JsonTextOffenders).ToList();

        AssertNone(offenders, "interface texts follow the same rule as the documentation, in every language");
    }

    [Fact]
    public void SecurityFiles_WhenReasonsAreRead_JoinNoSentencesWithASemicolon()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root, "security"), "*.json");

        var offenders = files.SelectMany(JsonTextOffenders).ToList();

        AssertNone(offenders, "the reasons of accepted findings and excluded routes follow the same rule as the documentation");
    }

    [Fact]
    public void CSharpComments_WhenSourcesAreRead_JoinNoSentencesWithASemicolon()
    {
        var files = CSharpFiles(["src", "tests", "tools"]);

        var offenders = files.SelectMany(file => CommentOffenders(file, IsCSharpComment)).ToList();

        AssertNone(offenders, "code comments follow the same rule as the documentation");
    }

    [Fact]
    public void CSharpMessages_WhenServerLiteralsAreRead_JoinNoSentencesWithASemicolon()
    {
        var files = CSharpFiles(["src"]);

        var offenders = files.SelectMany(MessageOffenders).ToList();

        AssertNone(offenders, "error texts, exceptions and log messages follow the same rule as the documentation");
    }

    [Fact]
    public void WebComments_WhenInterfaceSourcesAreRead_JoinNoSentencesWithASemicolon()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root, "web"), "*.*", SearchOption.AllDirectories)
            .Where(file => file.EndsWith(".ts", StringComparison.Ordinal) || file.EndsWith(".svelte", StringComparison.Ordinal) || file.EndsWith(".css", StringComparison.Ordinal))
            .Where(file => !IsBuildOutput(file));

        var offenders = files.SelectMany(file => CommentOffenders(file, IsWebComment)).ToList();

        AssertNone(offenders, "interface comments follow the same rule as the documentation");
    }

    [Fact]
    public void ScriptComments_WhenDeploymentFilesAreRead_JoinNoSentencesWithASemicolon()
    {
        var files = new[] { "deploy", "scripts", ".github" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Root, folder), "*.*", SearchOption.AllDirectories))
            .Concat(new[] { "verify.ps1", ".gitignore", ".editorconfig" }.Select(name => Path.Combine(Root, name)))
            .Where(file => !file.EndsWith(".pub", StringComparison.Ordinal));

        var offenders = files.SelectMany(file => CommentOffenders(file, IsScriptComment)).ToList();

        AssertNone(offenders, "script and configuration comments follow the same rule as the documentation");
    }

    [Theory]
    [InlineData("The server is busy; try again in a moment.", true)]
    [InlineData("Le serveur est occupé ; réessayez dans un instant.", true)]
    [InlineData("The server is busy. Try again in a moment.", false)]
    [InlineData("The loop `for (var i = 0; i < n; i++)` runs once.", false)]
    [InlineData("Fish &amp; chips are served.", false)]
    public void ProseRegex_WhenTextIsGiven_RecognisesASemicolonBetweenSentences(string text, bool expected)
    {
        var found = HasProseSemicolon(text);

        found.Should().Be(expected);
    }

    // The whole list is in the failure message, so one run shows every text left to fix.
    private static void AssertNone(List<string> offenders, string because) =>
        offenders.Count.Should().Be(0, "{0}. Offenders ({1}):{2}{3}", because, offenders.Count, Environment.NewLine, string.Join(Environment.NewLine, offenders));

    private static IEnumerable<string> MarkdownOffenders(string file)
    {
        var lines = File.ReadAllLines(file);
        var inFence = false;
        for (var index = 0; index < lines.Length; index++)
        {
            var trimmed = lines[index].TrimStart();
            if (trimmed.StartsWith(FenceMarker, StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                inFence = !inFence;
                continue;
            }

            if (inFence)
            {
                continue;
            }

            var next = index + 1 < lines.Length ? lines[index + 1].TrimStart() : string.Empty;
            if (HasProseSemicolon(lines[index]) || EndsWithOpenSemicolon(lines[index], next))
            {
                yield return Describe(file, index + 1, lines[index]);
            }
        }
    }

    private static IEnumerable<string> JsonTextOffenders(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        return TextsOf(document.RootElement, string.Empty)
            .Where(text => HasProseSemicolon(text.Value))
            .Select(text => $"{RelativePath(file)}: {text.Path}: {Shorten(text.Value)}")
            .ToList();
    }

    private static IEnumerable<(string Path, string Value)> TextsOf(JsonElement element, string path) => element.ValueKind switch
    {
        JsonValueKind.String => [(path, element.GetString() ?? string.Empty)],
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => TextsOf(property.Value, path.Length == 0 ? property.Name : $"{path}.{property.Name}")),
        JsonValueKind.Array => element.EnumerateArray().SelectMany((item, index) => TextsOf(item, $"{path}[{index}]")),
        _ => [],
    };

    private static IEnumerable<string> CommentOffenders(string file, Func<string, string?> commentText)
    {
        var lines = File.ReadAllLines(file);
        for (var index = 0; index < lines.Length; index++)
        {
            var comment = commentText(lines[index].Trim());
            var nextComment = index + 1 < lines.Length ? commentText(lines[index + 1].Trim()) : null;
            if (comment is not null && (HasProseSemicolon(comment) || EndsWithOpenSemicolon(comment, nextComment is null ? string.Empty : "text")))
            {
                yield return Describe(file, index + 1, lines[index]);
            }
        }
    }

    private static IEnumerable<string> MessageOffenders(string file)
    {
        var lines = File.ReadAllLines(file);
        var inRawString = false;
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            var isBoundary = line.Contains(RawStringMarker, StringComparison.Ordinal);
            inRawString ^= isBoundary && line.Split(RawStringMarker, StringSplitOptions.None).Length == 2;
            if (IsMessageWithSemicolon(line, inRawString && !isBoundary))
            {
                yield return Describe(file, index + 1, line);
            }
        }
    }

    // Inside a raw string the whole line is text. Elsewhere only the string literals are, and a comment line has none.
    private static bool IsMessageWithSemicolon(string line, bool insideRawString)
    {
        if (insideRawString)
        {
            return HasProseSemicolon(line);
        }

        return !line.TrimStart().StartsWith("//", StringComparison.Ordinal)
            && StringLiteral().Matches(line).Any(literal => !ProtocolValue().IsMatch(literal.Value) && MessageSemicolon().IsMatch(literal.Value));
    }

    private static string? IsCSharpComment(string trimmed) =>
        trimmed.StartsWith("//", StringComparison.Ordinal) ? trimmed : null;

    // A star-led line continues a block comment, which is how the stylesheets and the TypeScript files write theirs.
    private static string? IsWebComment(string trimmed) =>
        trimmed.StartsWith("//", StringComparison.Ordinal)
        || trimmed.StartsWith("/*", StringComparison.Ordinal)
        || trimmed.StartsWith("* ", StringComparison.Ordinal)
        || trimmed.StartsWith("<!--", StringComparison.Ordinal)
            ? trimmed
            : null;

    private static string? IsScriptComment(string trimmed) =>
        trimmed.StartsWith('#') && !trimmed.StartsWith("#!", StringComparison.Ordinal) ? trimmed : null;

    private static bool HasProseSemicolon(string text) =>
        ProseSemicolon().IsMatch(CodeAndEntities().Replace(text, "x"));

    // A wrapped paragraph can break the line right after the semicolon, unless the next line is the next item of a list.
    private static bool EndsWithOpenSemicolon(string line, string nextLine)
    {
        var text = CodeAndEntities().Replace(line, "x").TrimEnd();
        return OpenSemicolon().IsMatch(text)
            && nextLine.Length > 0
            && !ListItemStart().IsMatch(nextLine);
    }

    private static IEnumerable<string> CSharpFiles(string[] folders) =>
        folders.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(Root, folder), "*.cs", SearchOption.AllDirectories))
            .Where(file => !IsBuildOutput(file));

    private static bool IsBuildOutput(string file)
    {
        var parts = RelativePath(file).Split('/');
        return parts.Any(part => BuildOutputFolders.Contains(part, StringComparer.Ordinal));
    }

    private static string RelativePath(string file) => Path.GetRelativePath(Root, file).Replace('\\', '/');

    private static string Describe(string file, int line, string text) => $"{RelativePath(file)}:{line}: {Shorten(text.Trim())}";

    private static string Shorten(string text) => text.Length <= 140 ? text : text[..140] + "...";

    [GeneratedRegex(@"[^\s;][ \u00A0\u202F]?;[ \u00A0\u202F]+\S", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ProseSemicolon();

    [GeneratedRegex(@"[^\s;][ \u00A0\u202F]?;$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OpenSemicolon();

    [GeneratedRegex(@"[^\s;]; \S", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MessageSemicolon();

    // The content type of a response and a Content-Security-Policy are protocol values, where the semicolon is the syntax.
    [GeneratedRegex(@"^""(?:default-src |[\w+.-]+/[\w+.-]+; charset=)", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ProtocolValue();

    [GeneratedRegex(@"""(?:[^""\\\r\n]|\\.)*""", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"`[^`\r\n]*`|&#?\w+;", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CodeAndEntities();

    [GeneratedRegex(@"^(?:[-*+]|\d+[.)])\s|^\|", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ListItemStart();
}
