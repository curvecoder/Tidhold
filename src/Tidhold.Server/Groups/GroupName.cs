using System.Buffers;
using System.Globalization;
using System.Text;

namespace Tidhold.Server.Groups;

/// <summary>
/// A group name: trimmed, in Unicode composed form, without control or invisible characters, within the configured length,
/// compared without regard to case. Names that look the same are the same name.
/// </summary>
internal sealed record GroupName
{
    private GroupName(string value)
    {
        Value = value;
        Normalized = value.ToUpperInvariant();
    }

    public string Value { get; }

    /// <summary>Upper-case form stored in a unique column, so "Family" and "FAMILY" cannot both exist.</summary>
    public string Normalized { get; }

    /// <summary>The name, or null with the reason when the text cannot be one.</summary>
    public static (GroupName? Name, string? Error) Create(string text, int maximumLength)
    {
        if (HasHiddenCharacter(text))
        {
            return (null, "A group name cannot contain control or invisible characters.");
        }

        var composed = text.Normalize(NormalizationForm.FormC).Trim();
        if (composed.Length == 0)
        {
            return (null, "Give the group a name.");
        }

        return composed.Length > maximumLength
            ? (null, $"A group name has at most {maximumLength} characters.")
            : (new GroupName(composed), null);
    }

    // Control and format characters (zero-width spaces, direction marks) let two names look identical on screen; a lone
    // surrogate is not text at all and would make the composition step throw.
    private static bool HasHiddenCharacter(string text)
    {
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != OperationStatus.Done)
            {
                return true;
            }

            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format)
            {
                return true;
            }

            remaining = remaining[consumed..];
        }

        return false;
    }
}
