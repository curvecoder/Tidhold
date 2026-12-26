using System.Globalization;

namespace Tidhold.Sync.Remote;

/// <summary>What the entity tag of a file says: when the server wrote it, and its length (ADR 0044).</summary>
internal sealed record ServerTag(long WrittenTicks, long Length)
{
    /// <summary>Reads a tag, or null when it does not have the form Tidhold gives.</summary>
    public static ServerTag? Parse(string tag)
    {
        var parts = tag.Trim('"').Split('-');
        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var ticks)
            && long.TryParse(parts[1], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var length)
            ? new ServerTag(ticks, length)
            : null;
    }

    /// <summary>Whether a tag is of a version written before another one.</summary>
    public static bool IsOlder(string tag, string than) => Parse(tag) is { } first && Parse(than) is { } second && first.WrittenTicks < second.WrittenTicks;
}
