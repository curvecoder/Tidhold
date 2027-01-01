using Microsoft.Extensions.Logging;

namespace Tidhold.Sync.Local;

/// <summary>Ends many conflicts at once (ADR 0079). What changed since the user saw the list stays, with all its copies.</summary>
internal sealed partial class ConflictEnding(SyncFolder folder, ILogger logger)
{
    /// <summary>What the copy of each conflict and its original are now. One that cannot be read is left out: it cannot be ended.</summary>
    public IReadOnlyDictionary<string, string> ReadStamps(IEnumerable<string> paths)
    {
        var stamps = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            if (ReadStamp(path) is { } stamp)
            {
                stamps[path] = stamp;
            }
        }

        return stamps;
    }

    /// <summary>Whether the version set aside is no longer there. One that cannot be read may still be.</summary>
    public bool IsGone(string path)
    {
        try
        {
            return folder.CurrentStamp(path).Length == 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SyncException)
        {
            LogLeft(exception, path);
            return false;
        }
    }

    /// <summary>Keeps the same version of each conflict. Returns those that were left.</summary>
    /// <param name="paths">Paths of the versions set aside.</param>
    /// <param name="keepCopy">Whether the version set aside stays, rather than the original.</param>
    /// <param name="seen">What the files were when the user decided.</param>
    public IReadOnlyList<string> End(IReadOnlyList<string> paths, bool keepCopy, IReadOnlyDictionary<string, string> seen)
    {
        var left = new List<string>();
        foreach (var copies in paths.OrderByDescending(ConflictName.MomentOf).GroupBy(OriginalOf, StringComparer.Ordinal).Select(copies => copies.ToList()))
        {
            left.AddRange(copies.Exists(path => !seen.TryGetValue(path, out var stamp) || !string.Equals(stamp, ReadStamp(path), StringComparison.Ordinal)) ? copies : EndCopies(copies, keepCopy));
        }

        return left;
    }

    // The latest copy comes first. When it cannot take the place of the original, an older one must not.
    private List<string> EndCopies(List<string> copies, bool keepCopy)
    {
        if (!keepCopy)
        {
            return copies.FindAll(path => !TryEnd(path, keepCopy: false));
        }

        return TryEnd(copies[0], keepCopy: true) ? copies[1..].FindAll(path => !TryEnd(path, keepCopy: false)) : copies;
    }

    private bool TryEnd(string path, bool keepCopy)
    {
        try
        {
            return folder.EndConflict(path, keepCopy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SyncException)
        {
            // Open in a program, for instance. The others go on, and the page says how many are left.
            LogLeft(exception, path);
            return false;
        }
    }

    private string OriginalOf(string path)
    {
        try
        {
            return folder.FindOriginal(path) ?? path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Its folder went away. Without a stamp, the conflict stays.
            LogLeft(exception, path);
            return path;
        }
    }

    private string? ReadStamp(string path)
    {
        try
        {
            return folder.FindOriginal(path) is { } original && folder.CurrentStamp(path) is { Length: > 0 } copy ? $"{copy}|{folder.CurrentStamp(original)}" : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SyncException)
        {
            LogLeft(exception, path);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The conflict of {Path} cannot be ended now.")]
    private partial void LogLeft(Exception exception, string path);
}
