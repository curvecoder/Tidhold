using System.Text;

namespace Tidhold.Server.Files;

/// <summary>
/// A path inside a space (a home), as a client names it. It cannot hold <c>..</c>, <c>.</c>, an empty segment, a backslash or a
/// control character, so it can never point outside the folder it is resolved against (ADR 0008).
/// </summary>
internal sealed class RelativePath : IEquatable<RelativePath>
{
    private const int MaximumNameBytes = 255;
    private const char Separator = '/';

    private static readonly char[] WindowsReservedCharacters = ['<', '>', ':', '"', '|', '?', '*'];

    private static readonly HashSet<string> WindowsDeviceNames = new(
        ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
         "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "COM\u00B9", "COM\u00B2", "COM\u00B3", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3"],
        StringComparer.OrdinalIgnoreCase);

    private readonly string[] _segments;

    private RelativePath(string[] segments)
    {
        _segments = segments;
        Value = string.Join(Separator, segments);
    }

    /// <summary>The space itself.</summary>
    public static RelativePath Root { get; } = new([]);

    /// <summary>The names from the root down, in composed Unicode form.</summary>
    public IReadOnlyList<string> Segments => _segments;

    /// <summary>The path with <c>/</c> between names and no slash at either end. Empty for the root.</summary>
    public string Value { get; }

    public bool IsRoot => _segments.Length == 0;

    /// <summary>The last name, empty for the root.</summary>
    public string Name => IsRoot ? string.Empty : _segments[^1];

    /// <summary>The folder that holds this path. The root is its own parent.</summary>
    public RelativePath Parent => IsRoot ? Root : new RelativePath(_segments[..^1]);

    /// <summary>Reads a path sent by a client.</summary>
    /// <param name="text">Names separated by <c>/</c>. Empty, null or <c>/</c> mean the root.</param>
    /// <param name="rules">What names may contain on this server.</param>
    /// <returns>The path, or an error that says why the text was refused.</returns>
    public static (RelativePath? Path, string? Error) Parse(string? text, FileNameRules rules)
    {
        var trimmed = (text ?? string.Empty).Trim(Separator);
        if (trimmed.Length == 0)
        {
            return (Root, null);
        }

        var segments = trimmed.Split(Separator);
        for (var index = 0; index < segments.Length; index++)
        {
            var (name, error) = ReadName(segments[index], rules);
            if (name is null)
            {
                return (null, error);
            }

            segments[index] = name;
        }

        return Create(segments, rules);
    }

    /// <summary>The path of an entry named <paramref name="name"/> inside this folder.</summary>
    /// <param name="name">One name, without separator.</param>
    /// <param name="rules">What names may contain on this server.</param>
    /// <returns>The path, or an error that says why the name was refused.</returns>
    public (RelativePath? Path, string? Error) Append(string name, FileNameRules rules)
    {
        var (normalized, error) = ReadName(name, rules);
        return normalized is null ? (null, error) : Create([.. _segments, normalized], rules);
    }

    public bool Equals(RelativePath? other) => other is not null && string.Equals(Value, other.Value, StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as RelativePath);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);

    public override string ToString() => Value;

    private static (RelativePath? Path, string? Error) Create(string[] segments, FileNameRules rules)
    {
        var path = new RelativePath(segments);
        return path.Value.Length > rules.MaximumPathLength
            ? (null, $"The path is longer than {rules.MaximumPathLength} characters.")
            : (path, null);
    }

    private static (string? Name, string? Error) ReadName(string? text, FileNameRules rules)
    {
        if (string.IsNullOrEmpty(text) || text is "." or "..")
        {
            return (null, "A name cannot be empty, \".\" or \"..\".");
        }

        if (!HasOnlyPrintableText(text))
        {
            return (null, "A name cannot contain control characters or broken Unicode text.");
        }

        var name = text.Normalize(NormalizationForm.FormC);
        if (name.Contains(Separator, StringComparison.Ordinal) || name.Contains('\\', StringComparison.Ordinal))
        {
            return (null, "A name cannot contain a slash or a backslash.");
        }

        if (Encoding.UTF8.GetByteCount(name) > MaximumNameBytes)
        {
            return (null, $"A name cannot be longer than {MaximumNameBytes} bytes.");
        }

        // On Windows a colon opens an alternate data stream of the file before it, whatever the portable names setting says.
        if (rules.IsWindows && name.Contains(':', StringComparison.Ordinal))
        {
            return (null, "A name cannot contain a colon on this server.");
        }

        // Windows drops a final dot or space, so "name." would open "name" and "..." the folder itself.
        if ((rules.IsWindows || rules.PortableNames) && (name.EndsWith('.') || name.EndsWith(' ')))
        {
            return (null, "A name cannot end with a dot or a space.");
        }

        if (rules.PortableNames && name.IndexOfAny(WindowsReservedCharacters) >= 0)
        {
            return (null, "A name cannot contain < > : \" | ? or *.");
        }

        // On Windows a device name opens the device whatever the folder: "nul" would swallow an upload.
        var stem = name.Split('.')[0];
        return (rules.IsWindows || rules.PortableNames) && WindowsDeviceNames.Contains(stem)
            ? (null, $"\"{stem}\" is a device name on Windows.")
            : (name, null);
    }

    // The last two values of each plane are never text: XML answers cannot carry them, and normalizing one fails.
    private static bool IsNonCharacter(int value) => (value & 0xFFFE) == 0xFFFE;

    private static bool HasOnlyPrintableText(string text)
    {
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != System.Buffers.OperationStatus.Done
                || Rune.IsControl(rune)
                || IsNonCharacter(rune.Value)
                || IsDirectionOverride(rune.Value))
            {
                return false;
            }

            remaining = remaining[consumed..];
        }

        return true;
    }

    // Direction overrides make "gpj.exe" display as "exe.jpg": a classic way to disguise a file's type.
    private static bool IsDirectionOverride(int codePoint) => codePoint is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069);
}
