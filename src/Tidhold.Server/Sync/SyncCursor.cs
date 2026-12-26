using System.Globalization;

namespace Tidhold.Server.Sync;

/// <summary>The last line of the journal a client has seen, as the text it sends back.</summary>
internal sealed record SyncCursor(long Id, long Mark)
{
    private const int MarkDigits = 16;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Id}-{Mark:x16}");

    /// <summary>Reads a cursor, or null when the text is not one. The client is then asked to read everything again.</summary>
    public static SyncCursor? Parse(string? text)
    {
        var parts = (text ?? string.Empty).Split('-');
        return parts.Length == 2
            && parts[1].Length == MarkDigits
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && long.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var mark)
            ? new SyncCursor(id, mark)
            : null;
    }
}
