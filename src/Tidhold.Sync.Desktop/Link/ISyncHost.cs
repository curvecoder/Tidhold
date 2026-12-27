using Tidhold.Sync.Profiles;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>The synchronisation as the pages see it. Its members are used on the thread of the window.</summary>
internal interface ISyncHost
{
    /// <summary>Raised when anything below changed.</summary>
    event EventHandler? Updated;

    /// <summary>The main link, or null before the user signs in.</summary>
    SyncProfile? Profile { get; }

    /// <summary>Every linked folder, the main one first.</summary>
    IReadOnlyList<ISyncLink> Links { get; }

    /// <summary>Why the links could not be read, or null.</summary>
    string? Failure { get; }

    SyncSettings Settings { get; }

    /// <summary>Folder of the state of the links.</summary>
    string StateFolder { get; }

    Task<LinkProblem?> ConnectAsync(string server, string userName, string folder, string password, CancellationToken cancellationToken);

    /// <summary>Pauses a link, or all of them when it is null.</summary>
    Task PauseAsync(string? link = null);

    Task ResumeAsync(string? link = null);

    /// <summary>Starts a round of every link soon.</summary>
    void Synchronise();

    void AgreeToDeletions(string link, int count);

    /// <summary>Ends a conflict. False when a file changed meanwhile.</summary>
    Task<bool> EndConflictAsync(string link, string path, bool keepCopy);

    /// <summary>What a folder of Tidhold holds, as a link knows it.</summary>
    Task<IReadOnlyList<KnownEntry>> ListAsync(string link, string folder);

    /// <summary>Links another folder, or some files of it, to a folder of Tidhold.</summary>
    Task<LinkProblem?> AddAsync(FolderPair pair, CancellationToken cancellationToken);

    /// <summary>Gives a link other folders.</summary>
    Task<LinkProblem?> ChangeAsync(string link, FolderPair pair, CancellationToken cancellationToken);

    /// <summary>Forgets an added link. The files stay on both sides.</summary>
    Task<LinkProblem?> RemoveAsync(string link);

    /// <summary>Leaves out files and folders of a link.</summary>
    Task<LinkProblem?> ExcludeAsync(string link, IReadOnlyList<string> paths);

    Task<LinkProblem?> ChangePasswordAsync(string password, CancellationToken cancellationToken);

    Task<LinkProblem?> MoveStateAsync(string folder, CancellationToken cancellationToken);

    Task ChooseLanguageAsync(string language);

    /// <summary>Keeps whether the first page shows the recent changes.</summary>
    Task ShowRecentChangesAsync(bool isShown);

    Task<LinkProblem?> DisconnectAsync();
}
