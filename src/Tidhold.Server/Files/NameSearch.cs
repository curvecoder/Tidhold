using System.Globalization;
using System.Text;

namespace Tidhold.Server.Files;

/// <summary>A text looked for in names, whatever their case and accents (ADR 0030).</summary>
internal sealed class NameSearch(string text)
{
    private static readonly CompareInfo Names = CultureInfo.InvariantCulture.CompareInfo;

    private readonly bool _isPlainText = Ascii.IsValid(text);

    /// <summary>Whether the text names a folder too, so that it is looked for in paths.</summary>
    public bool IsAboutPaths { get; } = text.Contains('/', StringComparison.Ordinal);

    /// <summary>Whether the name holds the text. "ete" finds "Été".</summary>
    // The comparison that ignores accents is slow, and useless between two plain names: most of them are.
    public bool Matches(string name) =>
        name.Contains(text, StringComparison.OrdinalIgnoreCase)
        || (!(_isPlainText && Ascii.IsValid(name)) && Names.IndexOf(name, text, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0);
}
