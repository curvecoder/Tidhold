using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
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

    /// <summary>Links the main folder, to one folder of Tidhold or to all the files when <paramref name="remoteFolder"/> is empty.</summary>
    Task<LinkProblem?> ConnectAsync(string server, string userName, string folder, string password, CancellationToken cancellationToken, string remoteFolder = "");

    /// <summary>Pauses a link, or all of them when it is null.</summary>
    Task PauseAsync(string? link = null);

    Task ResumeAsync(string? link = null);

    /// <summary>Starts a round of every link soon.</summary>
    void Synchronise();

    /// <summary>What the user wants of the deletions a link announced.</summary>
    void Answer(string link, DeletionAnswer answer);

    /// <summary>Ends a conflict. False when a file changed meanwhile.</summary>
    Task<bool> EndConflictAsync(string link, string path, bool keepCopy);

    /// <summary>What a folder of Tidhold holds, as a link knows it.</summary>
    Task<IReadOnlyList<KnownEntry>> ListAsync(string link, string folder);

    /// <summary>What a folder of Tidhold holds, asked of the server. A link may follow only a part of it.</summary>
    /// <param name="folder">Path of the folder, or empty for the top.</param>
    /// <param name="share">The share it is in, or null for the user's own files.</param>
    /// <param name="cancellationToken">Gives up the request.</param>
    Task<IReadOnlyList<KnownEntry>> BrowseAsync(string folder, Guid? share, CancellationToken cancellationToken);

    /// <summary>What others share with the user.</summary>
    Task<IReadOnlyList<RemoteShare>> ReadSharesAsync(CancellationToken cancellationToken);

    /// <summary>Links another folder, or some files of it, to a folder of Tidhold.</summary>
    Task<LinkProblem?> AddAsync(FolderPair pair, CancellationToken cancellationToken);

    /// <summary>Gives a link other folders.</summary>
    Task<LinkProblem?> ChangeAsync(string link, FolderPair pair, CancellationToken cancellationToken);

    /// <summary>Forgets an added link. The files stay on both sides.</summary>
    Task<LinkProblem?> RemoveAsync(string link);

    /// <summary>Leaves out more files and folders of a link, and takes some back.</summary>
    Task<LinkProblem?> ExcludeAsync(string link, IReadOnlyList<string> leftOut, IReadOnlyList<string> takenBack);

    Task<LinkProblem?> ChangePasswordAsync(string password, CancellationToken cancellationToken);

    Task<LinkProblem?> MoveStateAsync(string folder, CancellationToken cancellationToken);

    Task ChooseLanguageAsync(string language);

    /// <summary>Keeps whether the first page shows the recent changes.</summary>
    Task ShowRecentChangesAsync(bool isShown);

    Task<LinkProblem?> DisconnectAsync();
}
