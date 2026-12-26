using Microsoft.Extensions.Logging;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Profiles;

/// <summary>A new link.</summary>
/// <param name="Profile">The link itself.</param>
/// <param name="IsPasswordProtected">False when no keyring answers and the password is in a file only the user can open.</param>
internal sealed record ProfileLink(SyncProfile Profile, bool IsPasswordProtected);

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

        if (await SyncProfile.FindOverlapAsync(root, places, cancellationToken).ConfigureAwait(false) is { } other)
        {
            return (null, new LinkProblem(LinkProblemKind.FolderShared, root, other));
        }

        if (File.Exists(places.ProfileFile(name)))
        {
            return (null, new LinkProblem(LinkProblemKind.AlreadyLinked, name));
        }

        var password = askPassword();
        var profile = new SyncProfile(address, userName, root, Environment.MachineName);
        using (var session = Open(name, profile, password, _ => { }))
        {
            if (session is null)
            {
                return (null, new LinkProblem(LinkProblemKind.InUse));
            }

            await session.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }

        var isProtected = await KeepPasswordAsync(name, password, cancellationToken).ConfigureAwait(false);
        await profile.SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
        return (new ProfileLink(profile, isProtected), null);
    }

    /// <summary>Opens a link to synchronise it.</summary>
    public async Task<(SyncSession? Session, LinkProblem? Problem)> OpenAsync(string name, Action<SyncStatus> onStatus, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { } profile)
        {
            return (null, new LinkProblem(LinkProblemKind.NotLinked, name));
        }

        var (store, _) = await PasswordStore.OpenAsync(places.StateFolder(name), name, cancellationToken).ConfigureAwait(false);
        if (await store.ReadSecretAsync(cancellationToken).ConfigureAwait(false) is not { Length: > 0 } password)
        {
            return (null, new LinkProblem(LinkProblemKind.PasswordUnreadable, name));
        }

        return Open(name, profile, password, onStatus) is { } session ? (session, null) : (null, new LinkProblem(LinkProblemKind.InUse));
    }

    /// <summary>Tries another app password, then keeps it. The link must not be open.</summary>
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

        await KeepPasswordAsync(name, password, cancellationToken).ConfigureAwait(false);
        return null;
    }

    /// <summary>Keeps the folders left out. They count from the next time the link is opened.</summary>
    public async Task ExcludeAsync(string name, IReadOnlyList<string> folders, CancellationToken cancellationToken)
    {
        if (await LoadAsync(name, cancellationToken).ConfigureAwait(false) is { } profile)
        {
            await (profile with { ExcludedFolders = folders }).SaveAsync(places.ProfileFile(name), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Forgets a link and its password. The files stay on both sides. <c>IsPasswordCleared</c> is false when the keyring does
    /// not answer.
    /// </summary>
    public async Task<(bool IsPasswordCleared, LinkProblem? Problem)> DisconnectAsync(string name, CancellationToken cancellationToken)
    {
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
        return (isCleared, null);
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
