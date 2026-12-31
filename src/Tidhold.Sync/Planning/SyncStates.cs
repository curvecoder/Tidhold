namespace Tidhold.Sync.Planning;

/// <summary>What stands at a path on one side.</summary>
internal enum EntryKind
{
    /// <summary>Nothing, for sure: the side was read whole, or was asked about this path.</summary>
    Missing,
    File,
    Folder,

    /// <summary>Something that cannot be read or synchronised, or a path nothing is known of. It is left alone on both sides.</summary>
    Unavailable,
}

/// <summary>An entry of the computer. <paramref name="Stamp"/> changes with each write: the length and the date on the disk.</summary>
internal sealed record LocalEntry(EntryKind Kind, string Stamp = "");

/// <summary>An entry of the server. <paramref name="Tag"/> is its entity tag, the one <c>If-Match</c> compares.</summary>
internal sealed record RemoteEntry(EntryKind Kind, string Tag = "");

/// <summary>
/// What both sides held when they last agreed on a path. <paramref name="Hash"/> is the SHA-256 of the content: two files may
/// have the same length and date, and only the content tells a renamed file from another one.
/// </summary>
internal sealed record AgreedEntry(EntryKind Kind, string Stamp = "", string Tag = "", string Hash = "");

/// <summary>What is known of the two sides when a round starts. A path in none of the maps of a side is missing there.</summary>
/// <param name="Local">Entries of the computer.</param>
/// <param name="Remote">Entries of the server.</param>
/// <param name="Agreed">Entries both sides held at the end of the last round.</param>
/// <param name="MayDeleteLocal">
/// False when an absent entry proves nothing on the server: a listing that was cut, or a journal the server no longer knows,
/// as after a restored backup.
/// </param>
/// <param name="MayDeleteRemote">False when an absent entry proves nothing on the computer: a disk that is not there.</param>
internal sealed record SyncSnapshot(
    IReadOnlyDictionary<string, LocalEntry> Local,
    IReadOnlyDictionary<string, RemoteEntry> Remote,
    IReadOnlyDictionary<string, AgreedEntry> Agreed,
    bool MayDeleteLocal = true,
    bool MayDeleteRemote = true)
{
    /// <summary>What the user left out. A folder renamed on the computer with some of it inside is still the same folder.</summary>
    public IReadOnlySet<string> LeftOut { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>Folders whose files must stay as the server has them. Empty when the files can only be received.</summary>
    public LockedFolders Locked { get; init; } = LockedFolders.None;

    /// <summary>Whether the server is right about the files nothing was ever agreed on (ADR 0079).</summary>
    public bool IsServerRight { get; init; }

    /// <summary>Whether what only the computer ever had goes to its trash. It is planned as a deletion the server made.</summary>
    public bool IsOnlyHereDeleted { get; init; }

    /// <summary>
    /// Folders that also hold entries that are not here, because they are the same on both sides and agreed on. Empty when the
    /// snapshot holds everything.
    /// </summary>
    public IReadOnlySet<string> PartlySame { get; init; } = new HashSet<string>(StringComparer.Ordinal);
}
