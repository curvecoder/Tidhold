using Tidhold.Sync.Profiles;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>The synchronisation as the pages see it. Its members are used on the thread of the window.</summary>
internal interface ISyncHost
{
    /// <summary>Raised when anything below changed.</summary>
    event EventHandler? Updated;

    /// <summary>The link, or null before the user signs in.</summary>
    SyncProfile? Profile { get; }

    /// <summary>What the last round told. Null while paused, or when the link could not be opened.</summary>
    SyncStatus? Status { get; }

    /// <summary>Why the link could not be opened, or null.</summary>
    LinkProblem? Problem { get; }

    /// <summary>An unexpected end of the synchronisation, or null.</summary>
    string? Failure { get; }

    bool IsPaused { get; }

    /// <summary>The last changes, the newest first.</summary>
    IReadOnlyList<SyncChange> Changes { get; }

    /// <summary>The highest folders of the server.</summary>
    IReadOnlyList<string> TopFolders { get; }

    SyncSettings Settings { get; }

    /// <summary>Folder of the state of the links.</summary>
    string StateFolder { get; }

    /// <summary>How far the round is, or null when no file moves.</summary>
    SyncProgress? ReadProgress();

    Task<LinkProblem?> ConnectAsync(string server, string userName, string folder, string password, CancellationToken cancellationToken);

    Task PauseAsync();

    Task ResumeAsync();

    /// <summary>Starts a round soon.</summary>
    void Synchronise();

    void AgreeToDeletions(int count);

    /// <summary>Ends a conflict. False when a file changed meanwhile.</summary>
    Task<bool> EndConflictAsync(string path, bool keepCopy);

    Task ExcludeAsync(IReadOnlyList<string> folders);

    Task<LinkProblem?> ChangePasswordAsync(string password, CancellationToken cancellationToken);

    Task<LinkProblem?> MoveStateAsync(string folder, CancellationToken cancellationToken);

    Task ChooseLanguageAsync(string language);

    Task<LinkProblem?> DisconnectAsync();
}
