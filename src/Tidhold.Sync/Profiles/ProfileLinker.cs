using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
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
    /// <summary>What to leave out, by its path below <see cref="RemoteFolder"/>, or null to keep the choices the link has.</summary>
    public IReadOnlyList<string>? Excluded { get; init; }
}

/// <summary>Links a folder to an account, opens a link and forgets it, for the window and for the command.</summary>
internal sealed partial class ProfileLinker(SyncPlaces places, SyncSettings settings, Func<Uri, HttpMessageHandler> createHandler, ILoggerFactory loggers)
{
    public Task<SyncProfile?> LoadAsync(string name, CancellationToken cancellationToken) => SyncProfile.LoadAsync(places.ProfileFile(name), cancellationToken);

    /// <summary>Checks what the user gave, tries it on the server, then keeps the link.</summary>
    /// <param name="name">Name of the profile.</param>
    /// <param name="server">Address of the server.</param>
    /// <param name="userName">User name in Tidhold.</param>
    /// <param name="folder">Folder of the computer.</param>
    /// <param name="askPassword">Gives the app password, once the rest is right.</param>
    /// <param name="cancellationToken">Gives up the attempt.</param>
    public async Task<(ProfileLink? Link, LinkProblem? Problem)> ConnectAsync(
        string name, string server, string userName, string folder, Func<string> askPassword, CancellationToken cancellationToken)
    {
        var (address, serverProblem) = SyncProfile.ReadServer(server);
        var (root, folderProblem) = SyncProfile.ReadFolder(folder, places);
        if (address is null || root is null)
        {
            return (null, serverProblem ?? folderProblem);
        }

        if (await FindTakenAsync(root, isForFiles: false, except: string.Empty, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            return (null, taken);
        }

        if (File.Exists(places.ProfileFile(name)))
        {
            return (null, new LinkProblem(LinkProblemKind.AlreadyLinked, name));
        }

        var password = askPassword();
        return await JoinAsync(name, new SyncProfile(address, userName, root, Environment.MachineName), password, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The links added to a main one, with their names.</summary>
    public async Task<IReadOnlyList<(string Name, SyncProfile Profile)>> LoadAddedAsync(string main, CancellationToken cancellationToken) =>
        [.. (await SyncProfile.LoadAllAsync(places, cancellationToken).ConfigureAwait(false)).Where(link => string.Equals(link.Profile.Main, main, StringComparison.Ordinal))];

    /// <summary>
    /// Adds a folder, or some files of it, to a main link, with the same account and password. The main link must not be open:
    /// it leaves out what the new one takes the next time it opens.
    /// </summary>
    public async Task<(string? Name, LinkProblem? Problem)> AddAsync(string main, FolderPair pair, CancellationToken cancellationToken)
    {
        if (await LoadAsync(main, cancellationToken).ConfigureAwait(false) is not { Main.Length: 0 } profile)
        {
            return (null, new LinkProblem(LinkProblemKind.NotLinked, main));
        }

        var added = new SyncProfile(profile.Server, profile.UserName, profile.Folder, profile.Computer) { Main = main };
        var (wanted, problem) = await ReadPairAsync(string.Empty, added, pair, cancellationToken).ConfigureAwait(false);
        if (wanted is null)
        {
            return (null, problem);
        }

        var alone = SyncSession.Reserve(places.StateFolder(main));
        if (alone is null)
        {
            return (null, new LinkProblem(LinkProblemKind.InUse));
        }

        await using (alone.ConfigureAwait(false))
        {
            if (await ReadPasswordAsync(main, cancellationToken).ConfigureAwait(false) is not { } password)
            {
                return (null, new LinkProblem(LinkProblemKind.PasswordUnreadable, main));
            }

            // The user may delete the copy the main folder has before its next round. That is not a deletion in Tidhold.
            ForgetLeftOut(places.StateFolder(main), [.. RemotePaths.Of(wanted)]);
            var name = Guid.NewGuid().ToString("N");
            var (link, refused) = await JoinAsync(name, wanted, password, cancellationToken).ConfigureAwait(false);
            return (link is null ? null : name, refused);
        }
    }

    /// <summary>
    /// Gives a link another folder of the computer, another folder of Tidhold or other files. The link must not be open. A
    /// folder that was only moved goes on where it was. Otherwise both sides are compared again, and nothing is deleted.
    /// </summary>
    public async Task<LinkProblem?> ChangeAsync(string name, FolderPair pair, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { } profile)
        {
            return new LinkProblem(LinkProblemKind.NotLinked, name);
        }

        // The main link is about all the files the password opens, whatever is asked here.
        var asked = profile.Main.Length == 0 ? pair with { RemoteFolder = string.Empty, Files = [] } : pair;
        var (wanted, problem) = await ReadPairAsync(name, profile, asked, cancellationToken).ConfigureAwait(false);
        if (wanted is null)
        {
            return problem;
        }

        if (await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return new LinkProblem(LinkProblemKind.PasswordUnreadable, name);
        }

        if (profile.Main.Length > 0 && await SetAsideAsync(profile, wanted, cancellationToken).ConfigureAwait(false) is { } refused)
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

                session.ForgetLeftOut([.. wanted.ExcludedFolders.Union(profile.ExcludedFolders, StringComparer.OrdinalIgnoreCase)]);
                await wanted.SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
                return null;
            }
        }

        var (link, notJoined) = await JoinAsync(name, wanted, password, cancellationToken).ConfigureAwait(false);
        if (link is not null && isElsewhere)
        {
            Forget(profile.Folder, SyncFolder.Release);
        }

        return notJoined;
    }

    // The main link goes on leaving out what a changed one no longer takes, as after a removal, and leaves it the rest.
    private async Task<LinkProblem?> SetAsideAsync(SyncProfile before, SyncProfile wanted, CancellationToken cancellationToken)
    {
        if (await LoadAsync(before.Main, cancellationToken).ConfigureAwait(false) is not { } main)
        {
            return new LinkProblem(LinkProblemKind.NotLinked, before.Main);
        }

        var dropped = RemotePaths.Of(before).Except(RemotePaths.Of(wanted), StringComparer.OrdinalIgnoreCase);
        return await KeepLeftOutAsync(before.Main, main with { ExcludedFolders = [.. main.ExcludedFolders.Union(dropped, StringComparer.OrdinalIgnoreCase)] }, RemotePaths.Of(wanted), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Forgets an added link. The files stay on both sides, and the main link goes on leaving them out: it would otherwise
    /// download them all at once.
    /// </summary>
    public async Task<(bool IsPasswordCleared, LinkProblem? Problem)> RemoveAsync(string name, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { Main.Length: > 0 } profile)
        {
            return (false, new LinkProblem(LinkProblemKind.NotLinked, name));
        }

        if (await LoadAsync(profile.Main, cancellationToken).ConfigureAwait(false) is { } main
            && await ExcludeAsync(profile.Main, [.. main.ExcludedFolders.Union(RemotePaths.Of(profile), StringComparer.OrdinalIgnoreCase)], cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return (false, refused);
        }

        return await DisconnectAsync(name, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens a link to synchronise it.</summary>
    public async Task<(SyncSession? Session, LinkProblem? Problem)> OpenAsync(string name, Action<SyncStatus> onStatus, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { } profile)
        {
            return (null, new LinkProblem(LinkProblemKind.NotLinked, name));
        }

        if (await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return (null, new LinkProblem(LinkProblemKind.PasswordUnreadable, name));
        }

        // Worked out from the links that exist, so that it never disagrees with them.
        var taken = (await LoadAddedAsync(name, cancellationToken).ConfigureAwait(false)).SelectMany(link => RemotePaths.Of(link.Profile));
        if (Open(name, profile with { ExcludedFolders = [.. profile.ExcludedFolders.Union(taken, StringComparer.OrdinalIgnoreCase)] }, password, onStatus) is not { } session)
        {
            return (null, new LinkProblem(LinkProblemKind.InUse));
        }

        session.OnLeftOut = (paths, token) => LeaveOutTooAsync(name, paths, token);
        return (session, null);
    }

    /// <summary>Tries another app password, then keeps it, also for the links added to this one. None of them may be open.</summary>
    public async Task<LinkProblem?> ChangePasswordAsync(string name, string password, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { } profile)
        {
            return new LinkProblem(LinkProblemKind.NotLinked, name);
        }

        using var session = Open(name, profile, password, _ => { });
        if (session is null)
        {
            return new LinkProblem(LinkProblemKind.InUse);
        }

        // Paths are told from the folder a password opens. Seen from another one, the files here would be taken for others.
        if (!await session.OpensSameSpaceAsync(cancellationToken).ConfigureAwait(false))
        {
            return new LinkProblem(LinkProblemKind.OtherSpace);
        }

        foreach (var link in (await LoadAddedAsync(name, cancellationToken).ConfigureAwait(false)).Select(link => link.Name).Prepend(name))
        {
            await KeepPasswordAsync(link, password, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>
    /// Keeps the folders left out. The link must not be open. What was agreed on there is forgotten at once: deleted here, then
    /// taken back before a round, it would be deleted in Tidhold.
    /// </summary>
    public async Task<LinkProblem?> ExcludeAsync(string name, IReadOnlyList<string> folders, CancellationToken cancellationToken) =>
        await LoadAsync(name, cancellationToken).ConfigureAwait(false) is { } profile
            ? await KeepLeftOutAsync(name, profile with { ExcludedFolders = folders }, profile.ExcludedFolders, cancellationToken).ConfigureAwait(false)
            : new LinkProblem(LinkProblemKind.NotLinked, name);

    // Saves a profile with other choices, once its state no longer counts on what they leave out, nor on what others take.
    private async Task<LinkProblem?> KeepLeftOutAsync(string name, SyncProfile profile, IEnumerable<string> alsoForgotten, CancellationToken cancellationToken)
    {
        var state = places.StateFolder(name);
        var alone = SyncSession.Reserve(state);
        if (alone is null)
        {
            return new LinkProblem(LinkProblemKind.InUse);
        }

        await using (alone.ConfigureAwait(false))
        {
            ForgetLeftOut(state, [.. profile.ExcludedFolders, .. alsoForgotten]);
            await profile.SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    private static void ForgetLeftOut(string state, IReadOnlyList<string> leftOut)
    {
        using var database = new SyncDatabase(Path.Combine(state, StateFiles.Database));
        database.ForgetAgreed(path => SyncFolder.IsLeftOut(leftOut, path));
    }

    // Called by the round of the link itself, which has the state.
    private async Task LeaveOutTooAsync(string name, IReadOnlyList<string> paths, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is { } profile)
        {
            await (profile with { ExcludedFolders = [.. profile.ExcludedFolders.Union(paths, StringComparer.OrdinalIgnoreCase)] }).SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
        }
    }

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
            var (isAddedCleared, problem) = await RemoveAsync(added, cancellationToken).ConfigureAwait(false);
            if (problem is not null)
            {
                return (false, problem);
            }

            areCleared &= isAddedCleared;
        }

        var folder = (await LoadAsync(name, cancellationToken).ConfigureAwait(false))?.Folder;
        var state = places.StateFolder(name);
        var alone = SyncSession.Reserve(state);
        if (alone is null)
        {
            return (false, new LinkProblem(LinkProblemKind.InUse));
        }

        bool isCleared;
        await using (alone.ConfigureAwait(false))
        {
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
        if (remote is null || (remote.Length == 0 && !isForFiles && profile.Main.Length > 0))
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

        if (await FindTakenAsync(root, isForFiles, name, cancellationToken).ConfigureAwait(false) is { } taken)
        {
            return (null, taken);
        }

        // Told from the folder, what is left out keeps its paths whatever the folder goes with.
        var known = profile.Main.Length > 0 ? FindKnown(profile.Main, remote) : remote;
        var wanted = profile with { Folder = root, RemoteFolder = known, Files = pair.Files, ExcludedFolders = pair.Excluded ?? profile.ExcludedFolders };
        var others = profile.Main.Length == 0 ? [] : await LoadAddedAsync(profile.Main, cancellationToken).ConfigureAwait(false);
        var met = others.FirstOrDefault(other => !string.Equals(other.Name, name, StringComparison.Ordinal) && RemotePaths.Meet(wanted, other.Profile)).Profile;
        return met is null ? (wanted, null) : (null, new LinkProblem(LinkProblemKind.RemoteFolderShared, remote, met.Folder));
    }

    // The name a folder already has in Tidhold. Written in another case, it would be made a second time beside it.
    private string FindKnown(string main, string remote)
    {
        var file = Path.Combine(places.StateFolder(main), StateFiles.Database);
        var found = string.Empty;
        foreach (var part in remote.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            var folders = KnownEntries.Read(file, found).Where(entry => entry.IsFolder && string.Equals(entry.Name, part, StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Name).ToList();
            var name = folders.Count == 0 || folders.Contains(part, StringComparer.Ordinal) ? part : folders[0];
            found = found.Length == 0 ? name : $"{found}/{name}";
        }

        return found;
    }

    private async Task<LinkProblem?> FindTakenAsync(string root, bool isForFiles, string except, CancellationToken cancellationToken)
    {
        if (await SyncProfile.FindOverlapAsync(root, isForFiles, places, except, cancellationToken).ConfigureAwait(false) is { } other)
        {
            return new LinkProblem(LinkProblemKind.FolderShared, root, other);
        }

        return await SyncProfile.FindAboveAsync(root, places, cancellationToken).ConfigureAwait(false) is { } above
            ? new LinkProblem(LinkProblemKind.FolderInsideAnother, root, above)
            : null;
    }

    // Tries the link on the server, then keeps it. Both sides are compared as for a new one.
    private async Task<(ProfileLink? Link, LinkProblem? Problem)> JoinAsync(string name, SyncProfile profile, string password, CancellationToken cancellationToken)
    {
        using (var session = Open(name, profile, password, _ => { }))
        {
            if (session is null)
            {
                return (null, new LinkProblem(LinkProblemKind.InUse));
            }

            if (!await session.ConnectAsync(cancellationToken).ConfigureAwait(false))
            {
                return (null, new LinkProblem(LinkProblemKind.RemoteFolderIsFile, profile.RemoteFolder));
            }
        }

        var isProtected = await KeepPasswordAsync(name, password, cancellationToken).ConfigureAwait(false);
        await profile.SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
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
        await store.WriteSecretAsync(password, cancellationToken).ConfigureAwait(false);
        return isProtected;
    }
}
