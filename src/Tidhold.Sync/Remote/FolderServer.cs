using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Remote;

/// <summary>
/// A server seen from one of its folders: the engine synchronises that folder as if it held all the files (ADR 0061).
/// </summary>
/// <param name="inner">The server itself.</param>
/// <param name="folder">Path of the folder there.</param>
internal sealed class FolderServer(ISyncServer inner, string folder) : ISyncServer
{
    public DateTimeOffset? Date => inner.Date;

    public async Task<ServerAccess> ReadAccessAsync(CancellationToken cancellationToken)
    {
        var access = await inner.ReadAccessAsync(cancellationToken).ConfigureAwait(false);
        return access with { Locked = access.Locked.SeenFrom(folder) };
    }

    public async Task<ServerListing> ReadTreeAsync(string path, Action<ServerEntry> take, CancellationToken cancellationToken)
    {
        var listing = await inner.ReadTreeAsync(In(path), Take, cancellationToken).ConfigureAwait(false);
        return path.Length == 0 && listing is { IsComplete: false, Cursor.Length: 0 } ? throw Gone() : listing;

        void Take(ServerEntry entry)
        {
            if (Seen(entry) is not { } seen)
            {
                return;
            }

            // Gone or unreadable while it was listed: what it holds is unknown, not deleted.
            if (seen.Path.Length == 0 && seen.Kind != EntryKind.Folder)
            {
                throw Gone();
            }

            take(seen);
        }
    }

    public async Task<ServerChanges> ReadChangesAsync(string cursor, CancellationToken cancellationToken)
    {
        var changes = await inner.ReadChangesAsync(cursor, cancellationToken).ConfigureAwait(false);
        var entries = changes.Entries.Select(Seen).OfType<ServerEntry>().ToList();

        // Renamed or deleted on the server: taken for a folder without files, it would empty the one of the computer.
        return entries.Exists(entry => entry.Path.Length == 0 && entry.Kind != EntryKind.Folder) ? throw Gone() : changes with { Entries = entries };
    }

    public async Task<ServerEntry> ReadEntryAsync(string path, CancellationToken cancellationToken) =>
        await inner.ReadEntryAsync(In(path), cancellationToken).ConfigureAwait(false) with { Path = path };

    public Task<bool> CreateFolderAsync(string path, CancellationToken cancellationToken) => inner.CreateFolderAsync(In(path), cancellationToken);

    public Task<string?> UploadAsync(string path, FileInfo file, string tag, CancellationToken cancellationToken) => inner.UploadAsync(In(path), file, tag, cancellationToken);

    public Task GiveUpUploadsAsync(Func<string, bool> isGone, CancellationToken cancellationToken) =>
        inner.GiveUpUploadsAsync(path => Out(path) is { Length: > 0 } below && isGone(below), cancellationToken);

    public async Task<ServerEntry?> DownloadAsync(string path, string tag, string target, CancellationToken cancellationToken) =>
        await inner.DownloadAsync(In(path), tag, target, cancellationToken).ConfigureAwait(false) is { } entry ? entry with { Path = path } : null;

    public Task<string?> CompareAsync(string path, string tag, FileInfo file, CancellationToken cancellationToken) => inner.CompareAsync(In(path), tag, file, cancellationToken);

    public Task<bool> DeleteAsync(string path, string tag, CancellationToken cancellationToken) => inner.DeleteAsync(In(path), tag, cancellationToken);

    public Task<bool> MoveAsync(string from, string to, string tag, CancellationToken cancellationToken) => inner.MoveAsync(In(from), In(to), tag, cancellationToken);

    public Task ListenAsync(Action onSignal, CancellationToken cancellationToken) => inner.ListenAsync(onSignal, cancellationToken);

    private string In(string path) => path.Length == 0 ? folder : $"{folder}/{path}";

    // The path as told from the folder, or null when it is elsewhere.
    private string? Out(string path)
    {
        if (string.Equals(path, folder, StringComparison.Ordinal))
        {
            return string.Empty;
        }

        return path.StartsWith(folder + "/", StringComparison.Ordinal) ? path[(folder.Length + 1)..] : null;
    }

    // What the server says of the top of the space concerns every folder.
    private ServerEntry? Seen(ServerEntry entry)
    {
        // So does what it says of a folder above this one: it may have been renamed with all it holds.
        if (entry.Path.Length == 0 || folder.StartsWith(entry.Path + "/", StringComparison.Ordinal))
        {
            return entry with { Path = string.Empty };
        }

        return Out(entry.Path) is { } path ? entry with { Path = path } : null;
    }

    private ServerUnavailableException Gone() =>
        new(ServerProblem.FolderGone, $"The folder {folder} is no longer in Tidhold. Nothing is deleted on this computer.");
}
