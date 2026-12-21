using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>Every text the server sends to the interface can be translated (ADR 0031).</summary>
public sealed partial class ServerTextsRulesTests
{
    [Fact]
    public void ProblemTexts_WhenTheServerIsRead_AllHaveAnEnglishTemplate()
    {
        var english = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(SolutionDirectory.Path, "web", "src", "locales", "en.json"))) ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var templates = english.Where(text => text.Key.StartsWith("server.", StringComparison.Ordinal)).Select(text => text.Value).ToHashSet(StringComparer.Ordinal);
        var sourceDirectory = Path.Combine(SolutionDirectory.Path, "src", "Tidhold.Server");

        var missing = Directory.EnumerateFiles(sourceDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(file => ProblemTextRegex().Matches(File.ReadAllText(file)).Select(match => (file, text: TemplateOf(match))))
            .Where(found => !templates.Contains(found.text))
            .Select(found => $"{Path.GetFileName(found.file)}: {found.text}")
            .ToList();

        missing.Should().BeEmpty("each error text needs a server.* key in web/src/locales/en.json and in every other language");
    }

    // An interpolated value becomes the placeholder named after its last member: {options.Value.NameMaximumLength} gives {nameMaximumLength}.
    private static string TemplateOf(Match match)
    {
        var text = match.Groups["text"].Value.Replace("\\\"", "\"", StringComparison.Ordinal);
        return match.Groups["interpolated"].Success
            ? InterpolationRegex().Replace(text, value =>
            {
                var member = value.Groups["expression"].Value.Split(':')[0].Split('.')[^1];
                return "{" + char.ToLowerInvariant(member[0]) + member[1..] + "}";
            })
            : text;
    }

    [GeneratedRegex(@"(?:title:|detail:|\.T\(|Refused\(StatusCodes\.Status[0-9]+[A-Za-z]+,|Problem\(|\[""[A-Za-z]+""\] = \[|Invalid\(|NotAllowed\(|NotFound\()\s*(?<interpolated>\$)?""(?<text>(?:[^""\\]|\\.)*)""", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ProblemTextRegex();

    [GeneratedRegex(@"\{(?<expression>[^}]+)\}", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex InterpolationRegex();
}
