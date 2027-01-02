using Tidhold.Sync.Local;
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

    /// <summary>Whether a change of the user waits for files left out to be in the trash of Tidhold.</summary>
    bool IsWaitingForTrash { get; }

    /// <summary>Stops putting them there. The user can go on with the rest later.</summary>
    void StopTrash();

    /// <summary>Folder of the state of the links.</summary>
    string StateFolder { get; }

    /// <summary>Links the main folder, to one folder of Tidhold or to all the files when <paramref name="remoteFolder"/> is empty.</summary>
    Task<LinkProblem?> ConnectAsync(string server, string userName, string folder, string password, CancellationToken cancellationToken, string remoteFolder = "", FirstComparison first = FirstComparison.KeepsBoth, IReadOnlyList<ComputerChoices>? taken = null);

    /// <summary>What the other computers of an account leave out of a folder, before it is linked here (ADR 0080).</summary>
    Task<IReadOnlyList<ComputerChoices>> ReadChoicesAsync(string server, string userName, string password, string remoteFolder, CancellationToken cancellationToken);

    /// <summary>
    /// What all the computers of the linked account leave out of a folder, this one included, even nothing. Null when the
    /// server cannot tell.
    /// </summary>
    Task<IReadOnlyList<ComputerChoices>?> ReadChoicesAsync(string remoteFolder, Guid? share, CancellationToken cancellationToken);

    /// <summary>When Tidhold last kept the folders and settings of this computer, or null.</summary>
    DateTimeOffset? SavedAt { get; }

    /// <summary>Whether the last try succeeded, or null before it.</summary>
    bool? IsSaved { get; }

    /// <summary>Keeps whether Tidhold keeps them. Otherwise, it forgets them.</summary>
    Task KeepComputerAsync(bool isKept);

    /// <summary>The computers of an account Tidhold keeps, before it is linked here. Null when the server cannot tell.</summary>
    Task<(IReadOnlyList<SavedComputer>? Computers, LinkProblem? Problem)> ReadComputersAsync(string server, string userName, string password, CancellationToken cancellationToken);

    /// <summary>Has Tidhold forget one of them.</summary>
    Task ForgetComputerAsync(string server, string userName, string password, Guid id, CancellationToken cancellationToken);

    /// <summary>Links the folders of such a computer, and takes its settings when they are given.</summary>
    /// <param name="server">Address of the server.</param>
    /// <param name="userName">User name in Tidhold.</param>
    /// <param name="password">App password.</param>
    /// <param name="folders">The folders to link.</param>
    /// <param name="settings">The settings to take, or null.</param>
    /// <param name="cancellationToken">Gives up the attempt.</param>
    /// <param name="leftAside">The folders of that computer the user does not want here. The others must not bring them back.</param>
    /// <returns>Why the account cannot be used, or what could not be taken.</returns>
    Task<(LinkProblem? Problem, IReadOnlyList<NotRestored> Left)> RestoreAsync(
        string server, string userName, string password, IReadOnlyList<SavedFolder> folders, SavedSettings? settings, CancellationToken cancellationToken, IReadOnlyList<SavedFolder>? leftAside = null);

    /// <summary>Keeps what the user decided about the other computers.</summary>
    /// <param name="link">Name of the link.</param>
    /// <param name="seenAt">The last change the user looked at.</param>
    /// <param name="hasSame">Whether the link leaves out the same as they do, or null for no change.</param>
    Task KeepChoicesAsync(string link, DateTimeOffset seenAt, bool? hasSame);

    /// <summary>Pauses a link, or all of them when it is null.</summary>
    Task PauseAsync(string? link = null);

    Task ResumeAsync(string? link = null);

    /// <summary>Takes back the folder of a link whose name another computer changed.</summary>
    Task TakeFolderBackAsync(string link);

    /// <summary>Starts a round of every link soon.</summary>
    void Synchronise();

    /// <summary>What the user wants of the deletions a link announced.</summary>
    void Answer(string link, DeletionAnswer answer);

    /// <summary>Ends a conflict. False when a file changed meanwhile.</summary>
    Task<bool> EndConflictAsync(string link, string path, bool keepCopy);

    /// <summary>Ends several conflicts in the same way. Returns those that were left, because a file changed meanwhile or is open.</summary>
    /// <param name="link">Name of the link.</param>
    /// <param name="paths">Paths of the versions set aside.</param>
    /// <param name="choice">Which version stays.</param>
    /// <param name="seen">What the files were when the user was asked, or null for the last round.</param>
    Task<IReadOnlyList<string>> EndConflictsAsync(string link, IReadOnlyList<string> paths, ConflictChoice choice, IReadOnlyDictionary<string, string>? seen = null);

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
    /// <param name="link">Name of the link.</param>
    /// <param name="leftOut">Paths to leave out.</param>
    /// <param name="takenBack">Paths to synchronise again.</param>
    /// <param name="filters">Patterns to add or to remove.</param>
    /// <param name="decision">What the user decided about the other computers at the same time, or null.</param>
    /// <returns>What is wrong, or what Tidhold still holds of what was just left out.</returns>
    Task<(LinkProblem? Problem, LeftOutEntries Found)> ExcludeAsync(string link, IReadOnlyList<string> leftOut, IReadOnlyList<string> takenBack, FilterChange? filters = null, ChoicesDecision? decision = null);

    /// <summary>Tells the user no more of some files left alone. They stay as they are.</summary>
    Task IgnoreAsync(string link, IReadOnlyList<IgnoredProblem> problems);

    /// <summary>Tells the user again of every file left alone, whatever the link.</summary>
    Task StopIgnoringAsync();

    /// <summary>Puts it in the trash of Tidhold. The files of this computer stay. Returns how many files could not go.</summary>
    /// <param name="link">Name of the link.</param>
    /// <param name="found">What was found.</param>
    /// <param name="onProgress">Told how many files are done.</param>
    /// <param name="cancellationToken">Stops between two files.</param>
    Task<int> TrashLeftOutAsync(string link, LeftOutEntries found, Action<int> onProgress, CancellationToken cancellationToken);

    Task<LinkProblem?> ChangePasswordAsync(string password, CancellationToken cancellationToken);

    Task<LinkProblem?> MoveStateAsync(string folder, CancellationToken cancellationToken);

    Task ChooseLanguageAsync(string language);

    /// <summary>Keeps from how many deletions at once the user is asked first.</summary>
    /// <param name="maximum">Most deletions without asking.</param>
    /// <param name="percent">Largest share of a folder without asking.</param>
    Task<LinkProblem?> LimitDeletionsAsync(int maximum, int percent);

    /// <summary>Keeps whether the first page shows the recent changes.</summary>
    Task ShowRecentChangesAsync(bool isShown);

    /// <summary>Keeps whether the graphics card draws the window, from the next start.</summary>
    Task UseGraphicsCardAsync(bool isUsed);

    Task<LinkProblem?> DisconnectAsync();
}
