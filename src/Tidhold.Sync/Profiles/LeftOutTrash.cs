using Microsoft.Extensions.Logging;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Profiles;

/// <summary>Puts in the trash of Tidhold what the user agreed to, and nothing else (ADR 0069).</summary>
/// <param name="server">The server, seen from the folder of the link.</param>
/// <param name="mayGo">Whether an entry is still left out, and is of no use to another link.</param>
/// <param name="logger">Journal of the client.</param>
internal sealed partial class LeftOutTrash(ISyncServer server, Func<string, EntryKind, bool> mayGo, ILogger<LeftOutTrash> logger)
{
    /// <summary>Returns how many files stay in Tidhold.</summary>
    public async Task<int> PutAsync(LeftOutEntries found, Action<int> onProgress, CancellationToken cancellationToken)
    {
        var (done, kept) = (0, 0);
        foreach (var entry in found.Entries)
        {
            if (entry.IsFolder && await TryWholeAsync(entry, cancellationToken).ConfigureAwait(false))
            {
                done += entry.Files.Count;
                onProgress(done);
                continue;
            }

            foreach (var (path, tag) in entry.Files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                kept += mayGo(path, EntryKind.File) && await TryAsync(path, tag, cancellationToken).ConfigureAwait(false) ? 0 : 1;
                onProgress(++done);
            }
        }

        return kept;
    }

    // The deletion of a folder takes all it holds then. It must hold only what the user was told of.
    private async Task<bool> TryWholeAsync(LeftOutEntry entry, CancellationToken cancellationToken)
    {
        if (!mayGo(entry.Path, EntryKind.Folder))
        {
            return false;
        }

        try
        {
            var tree = await server.ReadTreeAsync(entry.Path, cancellationToken).ConfigureAwait(false);
            return tree.IsComplete && tree.Entries.All(held => mayGo(held.Path, held.Kind) && IsKnown(entry, held)) && await TryAsync(entry.Path, string.Empty, cancellationToken).ConfigureAwait(false);
        }
        catch (SyncException exception)
        {
            LogNotTrashed(exception, entry.Path);
            return false;
        }
    }

    private static bool IsKnown(LeftOutEntry entry, ServerEntry held) =>
        held.Kind == EntryKind.Folder || (held.Kind == EntryKind.File && entry.Files.TryGetValue(held.Path, out var tag) && string.Equals(tag, held.Tag, StringComparison.Ordinal));

    private async Task<bool> TryAsync(string path, string tag, CancellationToken cancellationToken)
    {
        try
        {
            return await server.DeleteAsync(path, tag, cancellationToken).ConfigureAwait(false);
        }
        catch (SyncException exception)
        {
            LogNotTrashed(exception, path);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Path} could not go to the trash of Tidhold.")]
    private partial void LogNotTrashed(Exception exception, string path);
}
