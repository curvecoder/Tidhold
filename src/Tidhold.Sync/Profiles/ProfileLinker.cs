using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Profiles;

/// <summary>A new link.</summary>
/// <param name="Profile">The link itself.</param>
/// <param name="IsPasswordProtected">False when no keyring answers and the password is in a file only the user can open.</param>
internal sealed record ProfileLink(SyncProfile Profile, bool IsPasswordProtected);

/// <summary>What an added link joins (ADR 0061).</summary>
/// <param name="Folder">Folder of the computer.</param>
/// <param name="RemoteFolder">Folder of Tidhold, made when it is not there.</param>
/// <param name="Files">The only files of the folder to synchronise, or none for all.</param>
internal sealed record FolderPair(string Folder, string RemoteFolder, IReadOnlyList<string> Files)
{
    /// <summary>What to leave out beside the choices the link has, by its path below <see cref="RemoteFolder"/>.</summary>
    public IReadOnlyList<string> Excluded { get; init; } = [];

    /// <summary>What the link left out and must synchronise again.</summary>
    public IReadOnlyList<string> TakenBack { get; init; } = [];

    /// <summary>Patterns of what to leave out, beside those the link has, or no longer.</summary>
    public FilterChange Filters { get; init; } = FilterChange.None;

    /// <summary>The last change of the other computers the user looked at.</summary>
    public DateTimeOffset ChoicesSeenAt { get; init; }

    /// <summary>Whether to leave out the same as the other computers that say so, or null for no change.</summary>
    public bool? HasSameChoices { get; init; }

    /// <summary>What someone shares with the account, or null for its own files. Only told when the link is made.</summary>
    public RemoteShare? Share { get; init; }

    /// <summary>Who is right about the files the folder already holds. Only told when both sides are compared for the first time.</summary>
    public FirstComparison First { get; init; }

    /// <summary>
    /// The choices of a link once the user changed some. A round may have left out more since they were shown, which a whole
    /// list would undo.
    /// </summary>
    public static IReadOnlyList<string> Merge(IReadOnlyList<string> known, IReadOnlyList<string> leftOut, IReadOnlyList<string> takenBack) =>
        [.. known.Except(takenBack, StringComparer.OrdinalIgnoreCase).Union(leftOut, StringComparer.OrdinalIgnoreCase)];
}

/// <summary>Links a folder to an account, opens a link and forgets it, for the window and for the command.</summary>
/// <param name="places">Where the links and their state are.</param>
/// <param name="settings">Settings of the client.</param>
/// <param name="createHandler">Makes the connection to a server.</param>
/// <param name="loggers">Journal of the client.</param>
/// <param name="release">
/// Closes a link that runs, given its name, when a change takes something from it or gives it back. The others go on. Null
/// when this process runs no link.
/// </param>
internal sealed partial class ProfileLinker(
    SyncPlaces places, SyncSettings settings, Func<Uri, HttpMessageHandler> createHandler, ILoggerFactory loggers, Func<string, Task>? release = null)
{
    public Task<SyncProfile?> LoadAsync(string name, CancellationToken cancellationToken) => SyncProfile.LoadAsync(places.ProfileFile(name), cancellationToken);

    /// <summary>Checks what the user gave, tries it on the server, then keeps the link.</summary>
    /// <param name="name">Name of the profile.</param>
    /// <param name="server">Address of the server.</param>
    /// <param name="userName">User name in Tidhold.</param>
    /// <param name="folder">Folder of the computer.</param>
    /// <param name="askPassword">Gives the app password, once the rest is right.</param>
    /// <param name="cancellationToken">Gives up the attempt.</param>
    /// <param name="remoteFolder">The only folder of Tidhold to follow, or empty for everything.</param>
    /// <param name="first">What the first comparison does with the files that differ.</param>
    /// <param name="taken">Exclusions of other computers the user takes, in place from the start.</param>
    public async Task<(ProfileLink? Link, LinkProblem? Problem)> ConnectAsync(
        string name, string server, string userName, string folder, Func<string> askPassword, CancellationToken cancellationToken, string remoteFolder = "", FirstComparison first = FirstComparison.KeepsBoth,
        IReadOnlyList<ComputerChoices>? taken = null)
    {
        var (address, serverProblem) = SyncProfile.ReadServer(server);
        var (root, folderProblem) = SyncProfile.ReadFolder(folder, places);
        if (address is null || root is null)
        {
            return (null, serverProblem ?? folderProblem);
        }

        if (RemotePaths.Read(remoteFolder, LocalNames.Of(settings)) is not { } remote)
        {
            return (null, new LinkProblem(LinkProblemKind.RemoteFolderNotValid, remoteFolder));
        }

        if (await FindTakenAsync(root, except: string.Empty, cancellationToken).ConfigureAwait(false) is { } used)
        {
            return (null, used);
        }

        if (File.Exists(places.ProfileFile(name)) && !await IsLeftoverAsync(name, cancellationToken).ConfigureAwait(false))
        {
            return (null, new LinkProblem(LinkProblemKind.AlreadyLinked, name));
        }

        var password = askPassword();
        var profile = new SyncProfile(address, userName, root, Environment.MachineName);
        var wanted = profile with { RemoteFolder = await FindKnownAsync(profile, password, remote, cancellationToken).ConfigureAwait(false) };
        if (taken is { Count: > 0 })
        {
            wanted = wanted with
            {
                ExcludedFolders = FolderPair.Merge([], [.. taken.SelectMany(choices => choices.Excluded)], []),
                Filters = [.. taken.SelectMany(choices => choices.Filters).Distinct()],
                ChoicesSeenAt = taken.Max(choices => choices.ChangedAt),
            };
        }

        if (await SetAsideAsync([name], null, wanted, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return (null, refused);
        }

        return await JoinAsync(name, wanted, password, first, cancellationToken).ConfigureAwait(false);
    }

    // An account whose folders are all gone, as after a disconnection that was cut short.
    private async Task<bool> IsLeftoverAsync(string name, CancellationToken cancellationToken) =>
        await LoadAsync(name, cancellationToken).ConfigureAwait(false) is { HasFolder: false } && (await LoadAddedAsync(name, cancellationToken).ConfigureAwait(false)).Count == 0;

    /// <summary>The links added to a main one, with their names.</summary>
    public async Task<IReadOnlyList<(string Name, SyncProfile Profile)>> LoadAddedAsync(string main, CancellationToken cancellationToken) =>
        [.. (await SyncProfile.LoadAllAsync(places, cancellationToken).ConfigureAwait(false)).Where(link => string.Equals(link.Profile.Main, main, StringComparison.Ordinal))];

    /// <summary>
    /// Adds a folder, or some files of it, to a main link, with the same account and password. The main link leaves out what
    /// the new one takes the next time it opens. Without a folder, it may take one for all the files.
    /// </summary>
    public async Task<(string? Name, LinkProblem? Problem)> AddAsync(string main, FolderPair pair, CancellationToken cancellationToken)
    {
        if (await LoadAsync(main, cancellationToken).ConfigureAwait(false) is not { Main.Length: 0 } profile)
        {
            return (null, new LinkProblem(LinkProblemKind.NotLinked, main));
        }

        if (!profile.HasFolder && pair is { Share: null, Files.Count: 0 } && RemotePaths.Read(pair.RemoteFolder, LocalNames.Of(settings)) is { Length: 0 })
        {
            var refusal = await TakeMainFolderAsync(main, profile, pair, cancellationToken).ConfigureAwait(false);
            return (refusal is null ? main : null, refusal);
        }

        var added = new SyncProfile(profile.Server, profile.UserName, profile.Folder, profile.Computer) { Main = main, Share = pair.Share?.Id, ShareLabel = pair.Share?.Label ?? string.Empty };
        var (wanted, problem) = await ReadPairAsync(string.Empty, added, pair, cancellationToken).ConfigureAwait(false);
        if (wanted is null)
        {
            return (null, problem);
        }

        if (await ReadPasswordAsync(main, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return (null, new LinkProblem(LinkProblemKind.PasswordUnreadable, main));
        }

        wanted = wanted with { RemoteFolder = await FindKnownAsync(wanted, password, wanted.RemoteFolder, cancellationToken).ConfigureAwait(false) };
        var name = Guid.NewGuid().ToString("N") + (wanted.Share is null ? string.Empty : SyncPlaces.ShareEnd);
        IReadOnlyList<string> taken = profile.HasFolder ? [.. TakenPaths.Of(main, profile, wanted)] : [];
        if (release is not null && taken.Count == 0)
        {
            // The main folder keeps all it has, and goes on.
            return await SetAsideAsync([name, main], null, wanted, cancellationToken).ConfigureAwait(false) is { } refusal
                ? (null, refusal)
                : await JoinAddedAsync(name, wanted, password, pair.First, cancellationToken).ConfigureAwait(false);
        }

        await ReleaseAsync(main).ConfigureAwait(false);
        var alone = SyncSession.Reserve(places.StateFolder(main));
        if (alone is null)
        {
            return (null, new LinkProblem(LinkProblemKind.InUse));
        }

        await using (alone.ConfigureAwait(false))
        {
            if (await SetAsideAsync([name, main], null, wanted, cancellationToken).ConfigureAwait(false) is { } inUse)
            {
                return (null, inUse);
            }

            // The user may delete the copy the main folder has before its next round. That is not a deletion in Tidhold.
            ForgetLeftOut(places.StateFolder(main), taken, []);
            return await JoinAddedAsync(name, wanted, password, pair.First, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<(string? Name, LinkProblem? Problem)> JoinAddedAsync(string name, SyncProfile wanted, string password, FirstComparison first, CancellationToken cancellationToken)
    {
        var (link, refused) = await JoinAsync(name, wanted, password, first, cancellationToken).ConfigureAwait(false);
        return (link is null ? null : name, refused);
    }

    private Task ReleaseAsync(string name) => release?.Invoke(name) ?? Task.CompletedTask;

    private async Task<LinkProblem?> TakeMainFolderAsync(string name, SyncProfile profile, FolderPair pair, CancellationToken cancellationToken)
    {
        var (wanted, problem) = await ReadPairAsync(name, profile, pair, cancellationToken).ConfigureAwait(false);
        if (wanted is null)
        {
            return problem;
        }

        if (await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return new LinkProblem(LinkProblemKind.PasswordUnreadable, name);
        }

        wanted = wanted with { RemoteFolder = await FindKnownAsync(wanted, password, wanted.RemoteFolder, cancellationToken).ConfigureAwait(false) };
        return await SetAsideAsync([name], null, wanted, cancellationToken).ConfigureAwait(false)
            ?? (await JoinAsync(name, wanted, password, pair.First, cancellationToken).ConfigureAwait(false)).Problem;
    }

    /// <summary>
    /// Gives a link another folder of the computer, another folder of Tidhold or other files. The link must not be open. A
    /// folder that was only moved goes on where it was. Otherwise both sides are compared again, and nothing is deleted.
    /// </summary>
    public async Task<LinkProblem?> ChangeAsync(string name, FolderPair pair, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { HasFolder: true } profile)
        {
            return new LinkProblem(LinkProblemKind.NotLinked, name);
        }

        // The main link is about a whole folder, or about all the files the password opens.
        var asked = profile.Main.Length == 0 ? pair with { Files = [] } : pair;
        var (wanted, problem) = await ReadPairAsync(name, profile, asked, cancellationToken).ConfigureAwait(false);
        if (wanted is null)
        {
            return problem;
        }

        if (await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return new LinkProblem(LinkProblemKind.PasswordUnreadable, name);
        }

        if (!string.Equals(wanted.RemoteFolder, profile.RemoteFolder, StringComparison.Ordinal))
        {
            wanted = wanted with { RemoteFolder = await FindKnownAsync(profile, password, wanted.RemoteFolder, cancellationToken).ConfigureAwait(false) };
        }

        if (await SetAsideAsync([name], profile, wanted, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var isElsewhere = !string.Equals(wanted.Folder, profile.Folder, StringComparison.Ordinal);
        if (string.Equals(wanted.RemoteFolder, profile.RemoteFolder, StringComparison.Ordinal))
        {
            using var session = Open(name, wanted, password, _ => { });
            if (session is null)
            {
                return new LinkProblem(LinkProblemKind.InUse);
            }

            if (session.IsSameFolder())
            {
                if (isElsewhere)
                {
                    await session.SettleAsync(cancellationToken).ConfigureAwait(false);
                }

                session.ForgetLeftOut([.. wanted.ExcludedFolders.Union(profile.ExcludedFolders, StringComparer.OrdinalIgnoreCase)], [.. wanted.Filters, .. profile.Filters]);
                await wanted.SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
                return null;
            }
        }

        var (link, notJoined) = await JoinAsync(name, wanted, password, pair.First, cancellationToken).ConfigureAwait(false);
        if (link is not null && isElsewhere)
        {
            Forget(profile.Folder, SyncFolder.Release);
        }

        return notJoined;
    }

    // The other links go on leaving out what a changed one no longer takes, as after a removal, and leave it the rest.
    private async Task<LinkProblem?> SetAsideAsync(IReadOnlyList<string> except, SyncProfile? before, SyncProfile? wanted, CancellationToken cancellationToken)
    {
        foreach (var (name, profile) in (await SyncProfile.LoadAllAsync(places, cancellationToken).ConfigureAwait(false)).Where(link => !except.Contains(link.Name, StringComparer.Ordinal)))
        {
            var was = before is null ? [] : TakenPaths.Of(name, profile, before).ToList();
            var taken = wanted is null ? [] : TakenPaths.Of(name, profile, wanted).ToList();
            var dropped = was.Except(taken, StringComparer.OrdinalIgnoreCase).ToList();
            if (dropped.Count == 0 && !taken.Except(was, StringComparer.OrdinalIgnoreCase).Any())
            {
                // It leaves out what it did, and may go on.
                continue;
            }

            // Read again once it is closed: its last round may have left out more.
            await ReleaseAsync(name).ConfigureAwait(false);
            if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { HasFolder: true } closed)
            {
                continue;
            }

            var kept = closed with { ExcludedFolders = [.. closed.ExcludedFolders.Union(dropped, StringComparer.OrdinalIgnoreCase)] };
            if (await KeepLeftOutAsync(name, kept, taken, [], cancellationToken).ConfigureAwait(false) is { } refused)
            {
                return refused;
            }
        }

        return null;
    }

    /// <summary>
    /// Stops synchronising one folder of several. The files stay on both sides, and the other links go on leaving them out:
    /// they would otherwise send or download them all at once. The last folder goes with the account.
    /// </summary>
    public async Task<(bool IsPasswordCleared, LinkProblem? Problem)> RemoveAsync(string name, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { HasFolder: true } profile)
        {
            return (false, new LinkProblem(LinkProblemKind.NotLinked, name));
        }

        var main = profile.Main.Length > 0 ? profile.Main : name;
        var others = (await LoadAddedAsync(main, cancellationToken).ConfigureAwait(false)).Count(link => !string.Equals(link.Name, name, StringComparison.Ordinal));
        if (others == 0 && (profile.Main.Length == 0 || await LoadAsync(main, cancellationToken).ConfigureAwait(false) is not { HasFolder: true }))
        {
            return (false, new LinkProblem(LinkProblemKind.LastFolder, profile.Folder));
        }

        return profile.Main.Length > 0
            ? await DisconnectAsync(name, cancellationToken).ConfigureAwait(false)
            : (true, await RemoveMainFolderAsync(name, profile, cancellationToken).ConfigureAwait(false));
    }

    // The link stays without its folder: the others were added to it, and new ones need its account and its password.
    private async Task<LinkProblem?> RemoveMainFolderAsync(string name, SyncProfile profile, CancellationToken cancellationToken)
    {
        if (await SetAsideAsync([name], profile, null, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        var state = places.StateFolder(name);
        var alone = SyncSession.Reserve(state);
        if (alone is null)
        {
            return new LinkProblem(LinkProblemKind.InUse);
        }

        await using (alone.ConfigureAwait(false))
        {
            using (var database = new SyncDatabase(Path.Combine(state, StateFiles.Database)))
            {
                database.ForgetAgreed(_ => true);
            }

            await ForgetChoicesAsync(name, profile, cancellationToken).ConfigureAwait(false);
            var account = new SyncProfile(profile.Server, profile.UserName, string.Empty, profile.Computer) { ComputerId = profile.ComputerId };
            await account.SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
        }

        Forget(profile.Folder, SyncFolder.Release);
        return null;
    }

    /// <summary>What a folder of Tidhold holds, asked of the server, whatever the main link follows.</summary>
    /// <param name="main">Name of the main link.</param>
    /// <param name="folder">Path of the folder, or empty for the top.</param>
    /// <param name="share">The share it is in, or null for the account's own files.</param>
    /// <param name="cancellationToken">Gives up the request.</param>
    public Task<IReadOnlyList<KnownEntry>> BrowseAsync(string main, string folder, Guid? share, CancellationToken cancellationToken) =>
        AskAsync(main, share, server => server.ReadFolderAsync(folder, cancellationToken), [], cancellationToken);

    /// <summary>What others share with the account.</summary>
    public Task<IReadOnlyList<RemoteShare>> ReadSharesAsync(string main, CancellationToken cancellationToken) =>
        AskAsync(main, share: null, server => server.ReadSharesAsync(cancellationToken), [], cancellationToken);

    private async Task<T> AskAsync<T>(string main, Guid? share, Func<HttpSyncServer, Task<T>> ask, T withoutAccount, CancellationToken cancellationToken)
    {
        if (await LoadAsync(main, cancellationToken).ConfigureAwait(false) is not { } profile || await ReadPasswordAsync(main, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return withoutAccount;
        }

        using var handler = createHandler(profile.Server);
        using var server = AskOnly(profile with { Share = share }, password, handler);
        return await ask(server).ConfigureAwait(false);
    }

    /// <summary>Opens a link to synchronise it.</summary>
    public async Task<(SyncSession? Session, LinkProblem? Problem)> OpenAsync(string name, Action<SyncStatus> onStatus, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { HasFolder: true } profile)
        {
            return (null, new LinkProblem(LinkProblemKind.NotLinked, name));
        }

        if (await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return (null, new LinkProblem(LinkProblemKind.PasswordUnreadable, name));
        }

        var taken = TakenPaths.Of(name, profile, await SyncProfile.LoadAllAsync(places, cancellationToken).ConfigureAwait(false));
        if (Open(name, profile with { ExcludedFolders = [.. profile.ExcludedFolders.Union(taken, StringComparer.OrdinalIgnoreCase)] }, password, onStatus) is not { } session)
        {
            return (null, new LinkProblem(LinkProblemKind.InUse));
        }

        session.OnLeftOut = (more, token) => LeaveOutTooAsync(name, more, token);
        return (session, null);
    }

    /// <summary>Tries another app password, then keeps it, also for the links added to this one. None of them may be open.</summary>
    public async Task<LinkProblem?> ChangePasswordAsync(string name, string password, CancellationToken cancellationToken)
    {
        var links = (await LoadAddedAsync(name, cancellationToken).ConfigureAwait(false)).ToList();
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is { HasFolder: true } main)
        {
            links.Insert(0, (name, main));
        }

        if (links.Count == 0)
        {
            return new LinkProblem(LinkProblemKind.NotLinked, name);
        }

        if (await FindRefusalAsync(links, password, cancellationToken).ConfigureAwait(false) is { } refusal)
        {
            return refusal;
        }

        foreach (var link in links.Select(link => link.Name).Append(name).Distinct(StringComparer.Ordinal))
        {
            await KeepPasswordAsync(link, password, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    // Why a password cannot take the place of the one these links have, or null. The account's own files answer first: a share
    // may have been taken back, which says nothing of the password.
    private async Task<LinkProblem?> FindRefusalAsync(IReadOnlyList<(string Name, SyncProfile Profile)> links, string password, CancellationToken cancellationToken)
    {
        foreach (var (name, profile) in links.OrderBy(link => link.Profile.Share is not null))
        {
            using var session = Open(name, profile, password, _ => { });
            if (session is null)
            {
                return new LinkProblem(LinkProblemKind.InUse);
            }

            try
            {
                // Paths are told from the folder a password opens. Seen from another one, the files here would be taken for others.
                return await session.OpensSameSpaceAsync(cancellationToken).ConfigureAwait(false) ? null : new LinkProblem(LinkProblemKind.OtherSpace);
            }
            catch (ServerUnavailableException exception) when (exception.Problem == ServerProblem.ShareGone)
            {
                // The next one may still be there.
            }
        }

        // Every share was taken back. The server still tells whether it knows the password, by an exception when it does not.
        using var handler = createHandler(links[0].Profile.Server);
        using var server = AskOnly(links[0].Profile with { Share = null }, password, handler);
        await server.ReadSharesAsync(cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>
    /// Leaves out more files and folders, and takes some back. The link must not be open. What was agreed on there is forgotten
    /// at once: deleted here, then taken back before a round, it would be deleted in Tidhold.
    /// </summary>
    /// <param name="name">Name of the link.</param>
    /// <param name="leftOut">Paths to leave out.</param>
    /// <param name="takenBack">Paths to synchronise again.</param>
    /// <param name="cancellationToken">Gives up the change.</param>
    /// <param name="filters">Patterns to add or to remove.</param>
    public async Task<LinkProblem?> ExcludeAsync(string name, IReadOnlyList<string> leftOut, IReadOnlyList<string> takenBack, CancellationToken cancellationToken, FilterChange? filters = null) =>
        (await SaveChoicesAsync(name, leftOut, takenBack, filters, after => after, cancellationToken).ConfigureAwait(false)).Problem;

    /// <summary>
    /// The same, and tells what Tidhold still holds of what was just left out. Nothing for a share: its files are for its owner
    /// to sort.
    /// </summary>
    public async Task<(LinkProblem? Problem, LeftOutEntries Found)> ExcludeAndFindAsync(
        string name, IReadOnlyList<string> leftOut, IReadOnlyList<string> takenBack, FilterChange? filters, CancellationToken cancellationToken, ChoicesDecision? decision = null)
    {
        // The link as it was read for the change: a round may have left out more since the user saw it.
        var (problem, before, after) = await SaveChoicesAsync(name, leftOut, takenBack, filters, saved => decision?.Apply(saved) ?? saved, cancellationToken).ConfigureAwait(false);
        if (before is null || after is not { Share: null } || leftOut.Count + (filters?.Added.Count ?? 0) == 0)
        {
            return (problem, LeftOutEntries.None);
        }

        var isTaken = TakenPaths.Rule(name, after, await SyncProfile.LoadAllAsync(places, cancellationToken).ConfigureAwait(false));
        var names = LocalNames.Of(settings);
        var found = await Task.Run(
            () => LeftOutEntries.Find(
                KnownEntries.ReadAll(Path.Combine(places.StateFolder(name), StateFiles.Database)), before, after, isTaken, path => names.CanHold(path) && File.Exists(Path.Combine(after.Folder, path))),
            cancellationToken).ConfigureAwait(false);
        return (null, found);
    }

    private async Task<(LinkProblem? Problem, SyncProfile? Before, SyncProfile? After)> SaveChoicesAsync(
        string name, IReadOnlyList<string> leftOut, IReadOnlyList<string> takenBack, FilterChange? filters, Func<SyncProfile, SyncProfile> complete, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { HasFolder: true } profile)
        {
            return (new LinkProblem(LinkProblemKind.NotLinked, name), null, null);
        }

        var wanted = complete(profile with { ExcludedFolders = FolderPair.Merge(profile.ExcludedFolders, leftOut, takenBack), Filters = (filters ?? FilterChange.None).Apply(profile.Filters) });
        var problem = await KeepLeftOutAsync(name, wanted, profile.ExcludedFolders, profile.Filters, cancellationToken).ConfigureAwait(false);
        return problem is null ? (null, profile, wanted) : (problem, null, null);
    }

    /// <summary>
    /// Puts what was left out in the trash of Tidhold. The files of this computer stay, and so does what changed there
    /// meanwhile. Returns how many files could not go. Asked again after a failure, it goes on with the rest.
    /// </summary>
    /// <param name="name">Name of the link.</param>
    /// <param name="found">What was found.</param>
    /// <param name="onProgress">Told how many files are done.</param>
    /// <param name="cancellationToken">Stops between two entries.</param>
    public async Task<int> TrashLeftOutAsync(string name, LeftOutEntries found, Action<int> onProgress, CancellationToken cancellationToken)
    {
        // With other folders, the same paths would be other files.
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { HasFolder: true, Share: null } profile || !found.IsAbout(profile)
            || await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return found.Files;
        }

        // Synchronised again since it was found, by this link or by another, its deletion would reach this computer.
        var isTaken = TakenPaths.Rule(name, profile, await SyncProfile.LoadAllAsync(places, cancellationToken).ConfigureAwait(false));
        using var handler = createHandler(profile.Server);
        using var server = AskOnly(profile, password, handler);
        ISyncServer seen = profile.RemoteFolder.Length > 0 ? new FolderServer(server, profile.RemoteFolder) : server;
        var trash = new LeftOutTrash(seen, (path, kind) => LeftOutEntries.IsLeftOut(profile, path, kind) && !isTaken(path, kind), loggers.CreateLogger<LeftOutTrash>());
        return await trash.PutAsync(found, onProgress, cancellationToken).ConfigureAwait(false);
    }

    // Saves a profile with other choices, once its state no longer counts on what they leave out, nor on what others take.
    private async Task<LinkProblem?> KeepLeftOutAsync(string name, SyncProfile profile, IEnumerable<string> alsoForgotten, IReadOnlyList<ExclusionFilter> formerFilters, CancellationToken cancellationToken)
    {
        var state = places.StateFolder(name);
        var alone = SyncSession.Reserve(state);
        if (alone is null)
        {
            return new LinkProblem(LinkProblemKind.InUse);
        }

        await using (alone.ConfigureAwait(false))
        {
            ForgetLeftOut(state, [.. profile.ExcludedFolders, .. alsoForgotten], [.. profile.Filters, .. formerFilters]);
            await profile.SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    private static void ForgetLeftOut(string state, IReadOnlyList<string> leftOut, IReadOnlyList<ExclusionFilter> filters)
    {
        using var database = new SyncDatabase(Path.Combine(state, StateFiles.Database));
        SyncSession.ForgetLeftOut(database, leftOut, filters);
    }

    // Called by the round of the link itself, which has the state.
    private Task LeaveOutTooAsync(string name, LeftOutChoices more, CancellationToken cancellationToken) =>
        SyncProfile.UpdateAsync(places.ProfileFile(name), profile => profile.LeaveOutToo(more), cancellationToken);

    /// <summary>Tells the user no more of some files left alone (ADR 0070). The link may be open: nothing it does changes.</summary>
    public Task<SyncProfile?> IgnoreAsync(string name, IReadOnlyList<IgnoredProblem> problems, CancellationToken cancellationToken) =>
        SyncProfile.UpdateAsync(places.ProfileFile(name), profile => profile with { Ignored = [.. profile.Ignored.Union(problems)] }, cancellationToken);

    /// <summary>Keeps ignoring only the files that are still left alone.</summary>
    public Task<SyncProfile?> KeepIgnoredAsync(string name, IReadOnlySet<IgnoredProblem> current, CancellationToken cancellationToken) =>
        SyncProfile.UpdateAsync(places.ProfileFile(name), profile => profile with { Ignored = [.. profile.Ignored.Where(current.Contains)] }, cancellationToken);

    /// <summary>Tells the user again of every file left alone.</summary>
    public Task<SyncProfile?> StopIgnoringAsync(string name, CancellationToken cancellationToken) =>
        SyncProfile.UpdateAsync(places.ProfileFile(name), profile => profile with { Ignored = [] }, cancellationToken);

    /// <summary>
    /// Forgets a link and its password, after those added to it. The files stay on both sides. <c>IsPasswordCleared</c> is false when the keyring does
    /// not answer.
    /// </summary>
    public async Task<(bool IsPasswordCleared, LinkProblem? Problem)> DisconnectAsync(string name, CancellationToken cancellationToken)
    {
        var areCleared = true;
        foreach (var (added, _) in await LoadAddedAsync(name, cancellationToken).ConfigureAwait(false))
        {
            // One by one, as the user would: stopped in the middle, the main link still leaves their folders out.
            var (isAddedCleared, problem) = await DisconnectAsync(added, cancellationToken).ConfigureAwait(false);
            if (problem is not null)
            {
                return (false, problem);
            }

            areCleared &= isAddedCleared;
        }

        var profile = await LoadAsync(name, cancellationToken).ConfigureAwait(false);
        var folder = profile is { HasFolder: true } ? profile.Folder : null;
        if (await SetAsideAsync([name], folder is null ? null : profile, null, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return (false, refused);
        }

        var state = places.StateFolder(name);
        var alone = SyncSession.Reserve(state);
        if (alone is null)
        {
            return (false, new LinkProblem(LinkProblemKind.InUse));
        }

        bool isCleared;
        await using (alone.ConfigureAwait(false))
        {
            await ForgetChoicesAsync(name, profile, cancellationToken).ConfigureAwait(false);
            isCleared = await PasswordStore.ClearAsync(state, name, cancellationToken).ConfigureAwait(false);
            File.Delete(places.ProfileFile(name));
            Forget(state, StateFiles.Delete);
        }

        Forget(state, StateFiles.Release);
        if (folder is not null)
        {
            Forget(folder, SyncFolder.Release);
        }

        return (isCleared && areCleared, null);
    }

    // Checks what the user gave for a link, which keeps its account.
    private async Task<(SyncProfile? Wanted, LinkProblem? Problem)> ReadPairAsync(string name, SyncProfile profile, FolderPair pair, CancellationToken cancellationToken)
    {
        var names = LocalNames.Of(settings);
        var isForFiles = pair.Files.Count > 0;
        if (pair.Files.FirstOrDefault(file => file.Contains('/', StringComparison.Ordinal) || !names.CanHold(file) || names.IsIgnored(file)) is { } refused)
        {
            return (null, new LinkProblem(LinkProblemKind.FileNotValid, refused));
        }

        // An added folder that took all the files would leave nothing to the main one.
        var remote = RemotePaths.Read(pair.RemoteFolder, names);
        if (remote is null || (remote.Length == 0 && !isForFiles && profile is { Main.Length: > 0, Share: null }))
        {
            return (null, new LinkProblem(LinkProblemKind.RemoteFolderNotValid, pair.RemoteFolder));
        }

        var (root, folderProblem) = SyncProfile.ReadFolder(pair.Folder, places, isForFiles);
        if (root is null)
        {
            return (null, folderProblem);
        }

        // Followed as a file, a folder would take all it holds without being checked against the other links.
        if (pair.Files.FirstOrDefault(file => Directory.Exists(Path.Combine(root, file))) is { } notFile)
        {
            return (null, new LinkProblem(LinkProblemKind.FileNotValid, notFile));
        }

        if (await FindTakenAsync(root, name, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            return (null, taken);
        }

        var links = await SyncProfile.LoadAllAsync(places, cancellationToken).ConfigureAwait(false);
        var wanted = profile with { Folder = root, RemoteFolder = remote, Files = pair.Files, Filters = isForFiles ? [] : pair.Filters.Apply(profile.Filters) };
        if (!string.Equals(remote, profile.RemoteFolder, StringComparison.OrdinalIgnoreCase))
        {
            // What the other computers told, and what this one had in common with them, was about the other folder.
            wanted = wanted with { Shared = null, ChoicesSeenAt = default };
        }

        wanted = wanted with { HasSameChoices = pair.HasSameChoices ?? wanted.HasSameChoices, ChoicesSeenAt = pair.ChoicesSeenAt > wanted.ChoicesSeenAt ? pair.ChoicesSeenAt : wanted.ChoicesSeenAt };
        var met = links.FirstOrDefault(other => !string.Equals(other.Name, name, StringComparison.Ordinal) && ShareRemote(name, wanted, other.Name, other.Profile)).Profile;
        if (met is not null)
        {
            return (null, new LinkProblem(LinkProblemKind.RemoteFolderShared, remote, met.Folder));
        }

        // Told from the folder, what is left out keeps its paths whatever the folder goes with. So does what the others took.
        var released = name.Length > 0 && profile.HasFolder ? TakenPaths.Released(name, profile, wanted, links) : [];
        return (wanted with { ExcludedFolders = [.. FolderPair.Merge(profile.ExcludedFolders, pair.Excluded, pair.TakenBack).Union(released, StringComparer.OrdinalIgnoreCase)] }, null);
    }

    // Whether two links of one account would write the same files in Tidhold. The main one leaves out what the others take.
    private static bool ShareRemote(string name, SyncProfile wanted, string otherName, SyncProfile other)
    {
        if (wanted.Share != other.Share)
        {
            return false;
        }

        if (wanted.Main.Length == 0)
        {
            return string.Equals(other.Main, name, StringComparison.Ordinal) && RemotePaths.Covers(other, wanted);
        }

        return string.Equals(wanted.Main, otherName, StringComparison.Ordinal)
            ? RemotePaths.Covers(wanted, other)
            : string.Equals(wanted.Main, other.Main, StringComparison.Ordinal) && RemotePaths.Meet(wanted, other);
    }

    // The name a folder already has in Tidhold. Written in another case, it would be made a second time beside it.
    private async Task<string> FindKnownAsync(SyncProfile profile, string password, string remote, CancellationToken cancellationToken)
    {
        var found = string.Empty;
        using var handler = createHandler(profile.Server);
        using var server = AskOnly(profile, password, handler);
        foreach (var part in remote.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var folders = (await server.ReadFolderAsync(found, cancellationToken).ConfigureAwait(false)).Where(entry => entry.IsFolder && string.Equals(entry.Name, part, StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Name).ToList();
            var name = folders.Count == 0 || folders.Contains(part, StringComparer.Ordinal) ? part : folders[0];
            found = found.Length == 0 ? name : $"{found}/{name}";
        }

        return found;
    }

    // A connection that moves no file.
    private HttpSyncServer AskOnly(SyncProfile profile, string password, HttpMessageHandler handler) =>
        new(handler, profile.Server, profile.UserName, password, settings, new NoUploads(), new SyncMeter(settings, TimeProvider.System, _ => { })) { Share = profile.Share };

    private async Task<LinkProblem?> FindTakenAsync(string root, string except, CancellationToken cancellationToken)
    {
        if (await SyncProfile.FindSameAsync(root, places, except, cancellationToken).ConfigureAwait(false) is { } other)
        {
            return new LinkProblem(LinkProblemKind.FolderShared, root, other);
        }

        return await SyncProfile.FindAboveAsync(root, places, cancellationToken).ConfigureAwait(false) is { } above
            ? new LinkProblem(LinkProblemKind.FolderInsideAnother, root, above)
            : null;
    }

    // Tries the link on the server, then keeps it. Both sides are compared as for a new one.
    private async Task<(ProfileLink? Link, LinkProblem? Problem)> JoinAsync(string name, SyncProfile profile, string password, FirstComparison first, CancellationToken cancellationToken)
    {
        var isProtected = false;
        using (var session = Open(name, profile, password, _ => { }))
        {
            if (session is null)
            {
                return (null, new LinkProblem(LinkProblemKind.InUse));
            }

            if (!await session.ConnectAsync(async token => isProtected = await KeepPasswordAsync(name, password, token).ConfigureAwait(false), first, cancellationToken).ConfigureAwait(false))
            {
                return (null, new LinkProblem(LinkProblemKind.RemoteFolderIsFile, profile.RemoteFolder));
            }
        }

        // The state is already about this folder. Given up now, the link would name another one and never run again.
        await profile.SaveAsync(places.ProfileFile(name), CancellationToken.None).ConfigureAwait(false);
        return (new ProfileLink(profile, isProtected), null);
    }

    private async Task<string?> ReadPasswordAsync(string name, CancellationToken cancellationToken)
    {
        var (store, _) = await PasswordStore.OpenAsync(places.StateFolder(name), name, cancellationToken).ConfigureAwait(false);
        return await store.ReadSecretAsync(cancellationToken).ConfigureAwait(false) is { Length: > 0 } password ? password : null;
    }

    private void Forget(string state, Action<string> delete)
    {
        try
        {
            delete(state);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The link is already forgotten, and a new one starts over whatever this state holds.
            LogLeft(loggers.CreateLogger<ProfileLinker>(), exception, state);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The link is forgotten, but its state in {Folder} could not be deleted.")]
    private static partial void LogLeft(ILogger logger, Exception exception, string folder);

    private SyncSession? Open(string name, SyncProfile profile, string password, Action<SyncStatus> onStatus) =>
        SyncSession.Open(profile, password, places.StateFolder(name), settings, createHandler(profile.Server), onStatus, loggers);

    private async Task<bool> KeepPasswordAsync(string name, string password, CancellationToken cancellationToken)
    {
        var (store, isProtected) = await PasswordStore.OpenAsync(places.StateFolder(name), name, cancellationToken).ConfigureAwait(false);
        await PasswordStore.KeepAsync(store, places.StateFolder(name), password, cancellationToken).ConfigureAwait(false);
        return isProtected;
    }
}
