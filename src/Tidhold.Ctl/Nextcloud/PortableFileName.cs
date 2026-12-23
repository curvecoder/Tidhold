using System.Text;

namespace Tidhold.Ctl.Nextcloud;

/// <summary>
/// The names the server accepts for a file with its default <c>Tidhold:Files:PortableNames</c> (ADR 0008). tidholdctl does not
/// load the server, so its rules are repeated here: a name Nextcloud allows but Tidhold refuses is skipped and listed instead
/// of being written where the server could not open it.
/// </summary>
internal static class PortableFileName
{
    private const int MaximumNameBytes = 255;

    private static readonly char[] ReservedCharacters = ['/', '\\', '<', '>', ':', '"', '|', '?', '*'];

    private static readonly HashSet<string> DeviceNames = new(
        ["CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
         "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
         "COM\u00B9", "COM\u00B2", "COM\u00B3", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The name as Tidhold stores it, in Unicode form C, or null when Tidhold refuses it.</summary>
    public static string? Read(string name)
    {
        if (name is "" or "." or ".." || !HasOnlyPrintableText(name))
        {
            return null;
        }

        var normalized = name.Normalize(NormalizationForm.FormC);
        return Encoding.UTF8.GetByteCount(normalized) > MaximumNameBytes
            || normalized.IndexOfAny(ReservedCharacters) >= 0
            || normalized.EndsWith('.')
            || normalized.EndsWith(' ')
            || DeviceNames.Contains(normalized.Split('.')[0])
            ? null
            : normalized;
    }

    private static bool HasOnlyPrintableText(string text)
    {
        var remaining = text.AsSpan();
        while (!remaining.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(remaining, out var rune, out var consumed) != System.Buffers.OperationStatus.Done
                || Rune.IsControl(rune)
                || rune.Value is (>= 0x202A and <= 0x202E) or (>= 0x2066 and <= 0x2069))
            {
                return false;
            }

            remaining = remaining[consumed..];
        }

        return true;
    }
}
