using System.Collections.Frozen;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Net.Http.Headers;

namespace Tidhold.Server.Localization;

/// <summary>
/// Puts the texts the server writes in English (error titles and details, alerts) in another language, from the keys
/// starting with <c>server.</c> of the interface's translation files (ADR 0031). The English file holds each text as a
/// template whose <c>{name}</c> placeholders stand for the values the code puts in. A text that matches a template is
/// replaced by the same key of the other language, with the same values.
/// </summary>
internal sealed partial class ServerTexts
{
    /// <summary>Folder, next to the server, where the build copies the translation files of the interface.</summary>
    public const string FolderName = "locales";

    /// <summary>Language of the texts in the code, and the one used when no other fits.</summary>
    public const string Fallback = "en";

    private const string KeyPrefix = "server.";

    private readonly FrozenDictionary<string, FrozenDictionary<string, string>> _languages;
    private readonly FrozenDictionary<string, string> _exactKeys;
    private readonly (Regex Pattern, string[] Names, string Key)[] _templates;

    public ServerTexts(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> languages)
    {
        _languages = languages.ToFrozenDictionary(
            language => language.Key,
            language => language.Value.Where(text => text.Key.StartsWith(KeyPrefix, StringComparison.Ordinal)).ToFrozenDictionary(StringComparer.Ordinal),
            StringComparer.OrdinalIgnoreCase);
        var english = _languages.TryGetValue(Fallback, out var found) ? found : FrozenDictionary<string, string>.Empty;
        _exactKeys = english.Where(text => !Placeholder().IsMatch(text.Value)).ToFrozenDictionary(text => text.Value, text => text.Key, StringComparer.Ordinal);

        // The most precise first: a value at the start of a sentence would take the words of another one.
        _templates = [.. english.Where(text => Placeholder().IsMatch(text.Value)).OrderByDescending(text => Placeholder().Replace(text.Value, string.Empty).Length).Select(text => Compile(text.Key, text.Value))];
    }

    /// <summary>Languages there is a translation file for.</summary>
    public IReadOnlyCollection<string> Languages => _languages.Keys;

    /// <summary>Reads every translation file of <paramref name="folder"/>. A file is named after its language, such as <c>fr.json</c>.</summary>
    public static ServerTexts Load(string folder)
    {
        var languages = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(folder))
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
            {
                using var stream = File.OpenRead(file);
                var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                languages[Path.GetFileNameWithoutExtension(file)] = texts is null ? new Dictionary<string, string>(StringComparer.Ordinal) : new Dictionary<string, string>(texts, StringComparer.Ordinal);
            }
        }

        return new ServerTexts(languages);
    }

    /// <summary>
    /// The language to answer a request in: the first of its <c>Accept-Language</c> header, by preference, that has a file
    /// (the exact tag, then its base language), else English. The interface sends the language the account chose.
    /// </summary>
    public string LanguageOf(HttpRequest request)
    {
        var asked = request.GetTypedHeaders().AcceptLanguage
            .Where(language => language.Quality is not 0)
            .OrderByDescending(language => language.Quality ?? 1)
            .Select(language => language.Value.Value ?? string.Empty);
        foreach (var tag in asked)
        {
            if (_languages.ContainsKey(tag))
            {
                return _languages.Keys.First(name => string.Equals(name, tag, StringComparison.OrdinalIgnoreCase));
            }

            var baseLanguage = tag.Split('-')[0];
            if (_languages.ContainsKey(baseLanguage))
            {
                return _languages.Keys.First(name => string.Equals(name, baseLanguage, StringComparison.OrdinalIgnoreCase));
            }
        }

        return Fallback;
    }

    /// <summary>The text in <paramref name="language"/>. The text itself when it has no translation there.</summary>
    public string Translate(string text, string language)
    {
        if (string.Equals(language, Fallback, StringComparison.OrdinalIgnoreCase) || !_languages.TryGetValue(language, out var target))
        {
            return text;
        }

        if (_exactKeys.TryGetValue(text, out var key))
        {
            return target.TryGetValue(key, out var translated) && translated.Length > 0 ? translated : text;
        }

        foreach (var (pattern, names, templateKey) in _templates)
        {
            var match = pattern.Match(text);
            if (!match.Success || !target.TryGetValue(templateKey, out var template) || template.Length == 0)
            {
                continue;
            }

            var values = names.Select((name, index) => (name, match.Groups[index + 1].Value)).ToDictionary(pair => pair.name, pair => pair.Value, StringComparer.Ordinal);
            return Placeholder().Replace(template, placeholder => values.TryGetValue(placeholder.Groups["name"].Value, out var value) ? value : placeholder.Value);
        }

        return text;
    }

    private static (Regex Pattern, string[] Names, string Key) Compile(string key, string template)
    {
        var names = Placeholder().Matches(template).Select(match => match.Groups["name"].Value).ToArray();
        var pattern = "^" + string.Concat(Placeholder().Split(template).Select((part, index) => index % 2 == 0 ? Regex.Escape(part) : "(.*?)")) + "$";
        // The non-backtracking engine matches in time linear to the text, so a template cannot make a match run away.
        return (new Regex(pattern, RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.NonBacktracking, Regex.InfiniteMatchTimeout), names, key);
    }

    [GeneratedRegex(@"\{(?<name>[A-Za-z][A-Za-z0-9]*)\}", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Placeholder();
}
