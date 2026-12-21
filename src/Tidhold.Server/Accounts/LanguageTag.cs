using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Tidhold.Server.Accounts;

/// <summary>
/// A language tag the interface can be shown in: a lowercase language, an optional title-case script and an optional
/// uppercase or numeric region, such as <c>fr</c>, <c>pt-BR</c> or <c>zh-Hant-TW</c>. The interface loads a translation
/// file named after it, so nothing else is accepted.
/// </summary>
internal readonly partial record struct LanguageTag
{
    /// <summary>Longest tag kept: language, script and region with their separators.</summary>
    public const int MaximumLength = 11;

    private LanguageTag(string value) => Value = value;

    public string Value { get; }

    public static bool TryParse([NotNullWhen(true)] string? text, out LanguageTag tag)
    {
        tag = default;
        if (string.IsNullOrEmpty(text) || text.Length > MaximumLength || !Pattern().IsMatch(text))
        {
            return false;
        }

        tag = new LanguageTag(text);
        return true;
    }

    public override string ToString() => Value;

    [GeneratedRegex("^[a-z]{2,3}(-[A-Z][a-z]{3})?(-([A-Z]{2}|[0-9]{3}))?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Pattern();
}
