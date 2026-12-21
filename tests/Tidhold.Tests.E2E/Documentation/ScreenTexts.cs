using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tidhold.Tests.E2E.Documentation;

/// <summary>
/// The interface texts of one language, read from the translation files the interface is built from. The screenshots are
/// taken in every language, so the elements are found by the text the screen shows in that language rather than by an
/// English label.
/// </summary>
internal sealed partial class ScreenTexts
{
    private readonly Dictionary<string, string> _texts;

    private ScreenTexts(string language, Dictionary<string, string> texts)
    {
        Language = language;
        _texts = texts;
    }

    /// <summary>The language tag, which is also the suffix of the image files.</summary>
    public string Language { get; }

    /// <summary>The name of the language in the account's language list, such as "Français".</summary>
    public string LanguageName => T("language.name");

    public bool IsFrench => string.Equals(Language, "fr", StringComparison.Ordinal);

    /// <summary>Root of the repository, written by the test project because build outputs live outside it (charter 1.1).</summary>
    public static string RepositoryRoot { get; } =
        typeof(ScreenTexts).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attribute => string.Equals(attribute.Key, "SolutionDirectory", StringComparison.Ordinal))?.Value
        ?? throw new InvalidOperationException("The SolutionDirectory assembly metadata written by the test project is missing.");

    public static ScreenTexts Load(string language)
    {
        var file = Path.Combine(RepositoryRoot, "web", "src", "locales", $"{language}.json");
        var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(file))
            ?? throw new InvalidOperationException($"The translation file {file} holds no texts.");
        return new ScreenTexts(language, texts);
    }

    /// <summary>The text of <paramref name="key"/> with its named values filled, as the interface's t() does.</summary>
    public string T(string key, params (string Name, string Value)[] values)
    {
        var text = _texts.TryGetValue(key, out var found) ? found : throw new KeyNotFoundException($"No interface text has the key {key} in {Language}.json.");
        var named = values.ToDictionary(value => value.Name, value => value.Value, StringComparer.Ordinal);
        return Placeholder().Replace(text, match => named.TryGetValue(match.Groups["name"].Value, out var value) ? value : match.Value);
    }

    [GeneratedRegex(@"\{(?<name>\w+)\}", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Placeholder();
}
