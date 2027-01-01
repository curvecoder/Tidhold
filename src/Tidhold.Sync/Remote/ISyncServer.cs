using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Remote;

/// <summary>An entry of the server with what a copy of it needs.</summary>
internal sealed record ServerEntry(string Path, EntryKind Kind, string Tag = "", long Size = 0, DateTimeOffset? ModifiedAt = null);

/// <summary>A listing of the server.</summary>
/// <param name="IsComplete">False when it was cut: an absent entry then proves nothing.</param>
internal sealed record ServerTree(string Cursor, IReadOnlyList<ServerEntry> Entries, bool IsComplete);

/// <summary>The end of a listing whose entries were given one after the other.</summary>
/// <param name="Cursor">Place in the journal it stands for.</param>
/// <param name="IsComplete">False when it was cut: an absent entry then proves nothing.</param>
internal sealed record ServerListing(string Cursor, bool IsComplete);

/// <summary>What changed since a cursor, or <paramref name="Reset"/> when the server does not know it.</summary>
internal sealed record ServerChanges(string Cursor, bool Reset, bool More, IReadOnlyList<ServerEntry> Entries);

/// <summary>
/// What the engine asks of the server. A write whose condition no longer holds returns null or false, and the next round looks
/// again. <see cref="SyncException"/> concerns one entry, <see cref="ServerUnavailableException"/> the whole round.
/// </summary>
internal interface ISyncServer
{
    /// <summary>The date the server gave with its last answer, or null.</summary>
    DateTimeOffset? Date { get; }

    /// <summary>What may be done with the files now. The owner of a share may change it at any time.</summary>
    Task<ServerAccess> ReadAccessAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Lists all that a folder holds. The entries are given one after the other and not held here: there may be hundreds of
    /// thousands of them.
    /// </summary>
    Task<ServerListing> ReadTreeAsync(string path, Action<ServerEntry> take, CancellationToken cancellationToken);

    Task<ServerChanges> ReadChangesAsync(string cursor, CancellationToken cancellationToken);

    Task<ServerEntry> ReadEntryAsync(string path, CancellationToken cancellationToken);

    /// <summary>Makes a folder. True when it is there afterwards.</summary>
    Task<bool> CreateFolderAsync(string path, CancellationToken cancellationToken);

    /// <summary>
    /// Sends a file, on condition that the server still holds <paramref name="tag"/>, or nothing when it is empty. Returns the
    /// new tag, or null when the condition no longer holds.
    /// </summary>
    Task<string?> UploadAsync(string path, FileInfo file, string tag, CancellationToken cancellationToken);

    /// <summary>
    /// Gives up the unfinished uploads of files that are gone. The server lets an account have only a few at once.
    /// </summary>
    Task GiveUpUploadsAsync(Func<string, bool> isGone, CancellationToken cancellationToken);

    /// <summary>Fetches the version <paramref name="tag"/> of a file. Null when the server holds another one.</summary>
    Task<ServerEntry?> DownloadAsync(string path, string tag, string target, CancellationToken cancellationToken);

    /// <summary>
    /// Compares a file with the version <paramref name="tag"/> of the server without downloading it. Returns the SHA-256 of the
    /// file when both are the same, and null when they differ or when the server cannot tell.
    /// </summary>
    Task<string?> CompareAsync(string path, string tag, FileInfo file, CancellationToken cancellationToken);

    /// <summary>Puts an entry in the server's trash, on condition that it still has <paramref name="tag"/> when one is given.</summary>
    Task<bool> DeleteAsync(string path, string tag, CancellationToken cancellationToken);

    /// <summary>
    /// Gives an entry another path, on condition that it still has <paramref name="tag"/> when one is given, and that nothing
    /// stands at the new path.
    /// </summary>
    Task<bool> MoveAsync(string from, string to, string tag, CancellationToken cancellationToken);

    /// <summary>
    /// Calls <paramref name="onSignal"/> once the server listens, then at each change, until the server ends the stream. The
    /// first call covers what changed while nothing listened.
    /// </summary>
    Task ListenAsync(Action onSignal, CancellationToken cancellationToken);
}

/// <summary>Uploads in parts that a cut left unfinished, so that they go on rather than start again, even after a restart.</summary>
internal interface IPendingUploads
{
    /// <summary>The upload under way of a path, with the stamp of the file it was begun for, or null.</summary>
    (Guid Id, string Stamp)? Find(string path);

    /// <summary>Paths of the uploads under way.</summary>
    IReadOnlyCollection<string> ReadPaths();

    void Remember(string path, Guid id, string stamp);

    void Forget(string path);
}

/// <summary>Shorter forms of the requests.</summary>
internal static class SyncServerListings
{
    /// <summary>Lists a folder and holds all its entries. Only for one that is small, or whose entries all matter.</summary>
    public static async Task<ServerTree> ReadTreeAsync(this ISyncServer server, string path, CancellationToken cancellationToken)
    {
        var entries = new List<ServerEntry>();
        var listing = await server.ReadTreeAsync(path, entries.Add, cancellationToken).ConfigureAwait(false);
        return new ServerTree(listing.Cursor, entries, listing.IsComplete);
    }
}
