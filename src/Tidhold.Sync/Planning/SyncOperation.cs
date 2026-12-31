namespace Tidhold.Sync.Planning;

/// <summary>What to do with one path. The history of the user keeps the numbers of these: a new one goes last.</summary>
internal enum SyncAction
{
    /// <summary>Both sides already hold the same kind of entry: only note it.</summary>
    Agree,

    /// <summary>Both sides lost the entry: only forget it.</summary>
    Forget,

    /// <summary>Compare two files that appeared or changed on both sides, and keep both when they differ.</summary>
    Reconcile,

    CreateLocalFolder,
    CreateRemoteFolder,

    /// <summary>Send the file, on condition that the server still holds <see cref="SyncOperation.Tag"/>, or nothing.</summary>
    Upload,

    /// <summary>Fetch the file, on condition that the computer still holds <see cref="SyncOperation.Stamp"/>, or nothing.</summary>
    Download,

    /// <summary>
    /// Give the entry at <see cref="SyncOperation.From"/> its new path on the server, as the user did on the computer. The stamp
    /// and the tag are those of a file, and are empty for a folder.
    /// </summary>
    MoveRemote,

    /// <summary>Put the computer's copy in its trash, once the server confirmed that the entry is gone.</summary>
    DeleteLocal,

    /// <summary>Put the server's copy in its trash, on condition that it still has <see cref="SyncOperation.Tag"/>.</summary>
    DeleteRemote,

    /// <summary>
    /// A file on one side and a folder on the other: the computer's one takes the name of a conflict, and both are kept. What
    /// was agreed at or below the path is forgotten, or the next round would take the free name for a deletion.
    /// </summary>
    SetLocalAside,

    /// <summary>
    /// Give the entry at <see cref="SyncOperation.From"/> its new path on the computer, as someone did on the server. The stamp
    /// and the tag are those of a file, and are empty for a folder.
    /// </summary>
    MoveLocal,

    /// <summary>
    /// Put the server's version of a protected file back, on condition that the computer still holds
    /// <see cref="SyncOperation.Stamp"/>, or nothing. What it replaces goes to the trash of the computer.
    /// </summary>
    Restore,

    /// <summary>Undo on the computer the move of a protected entry, which stands at <see cref="SyncOperation.From"/> now.</summary>
    MoveBack,
}

/// <summary>One step of a round, with what each side held when it was planned. The step is dropped if that is no longer true.</summary>
/// <param name="Path">Path from the top of the synchronised folder, with <c>/</c> as separator.</param>
/// <param name="Stamp">Stamp the computer's file must still have, or empty when nothing may stand there.</param>
/// <param name="Tag">Entity tag the server's file must still have, or empty when nothing may stand there.</param>
/// <param name="From">Path a move starts from, or empty.</param>
internal sealed record SyncOperation(SyncAction Action, string Path, string Stamp = "", string Tag = "", string From = "")
{
    /// <summary>Whether the server's version takes the place of the computer's one when they differ, instead of keeping both (ADR 0079).</summary>
    public bool IsServerRight { get; init; }
}
