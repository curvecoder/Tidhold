using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Profiles;

/// <summary>The folders and settings of the computers of an account, kept in Tidhold (ADR 0082).</summary>
internal sealed partial class ProfileLinker
{
    /// <summary>
    /// What Tidhold must keep of this computer, with its account, which gets a number the first time. Null without a folder or
    /// a password.
    /// </summary>
    public async Task<(KnownAccount Account, SavedContent Content)?> ReadForSavingAsync(string main, CancellationToken cancellationToken)
    {
        if (await LoadAsync(main, cancellationToken).ConfigureAwait(false) is not { } profile || await ReadPasswordAsync(main, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return null;
        }

        var added = (await LoadAddedAsync(main, cancellationToken).ConfigureAwait(false)).Select(link => link.Profile);
        var folders = (profile.HasFolder ? added.Prepend(profile) : added).Select(SavedFolder.Of).ToList();
        if (folders.Count == 0)
        {
            return null;
        }

        if (profile.ComputerId == Guid.Empty)
        {
            profile = await SyncProfile.UpdateAsync(places.ProfileFile(main), known => known with { ComputerId = Guid.NewGuid() }, cancellationToken).ConfigureAwait(false) ?? profile;
        }

        return (new KnownAccount(profile, password), new SavedContent(folders, SavedSettings.Of(settings)));
    }

    /// <summary>Has Tidhold keep this computer. False when the server cannot, or when the password only opens one folder.</summary>
    public async Task<bool> SaveComputerAsync(KnownAccount account, SavedContent content, CancellationToken cancellationToken)
    {
        using var handler = createHandler(account.Profile.Server);
        using var server = AskOnly(account.Profile with { Share = null }, account.Password, handler);
        return await server.WriteComputerAsync(account.Profile.ComputerId, account.Profile.Computer, content, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The account Tidhold keeps this computer for, or null when it keeps nothing of it.</summary>
    public async Task<KnownAccount?> ReadForForgettingAsync(string main, CancellationToken cancellationToken) =>
        await LoadAsync(main, cancellationToken).ConfigureAwait(false) is { } profile && profile.ComputerId != Guid.Empty
        && await ReadPasswordAsync(main, cancellationToken).ConfigureAwait(false) is { } password
            ? new KnownAccount(profile, password)
            : null;

    /// <summary>Takes back what Tidhold keeps of this computer.</summary>
    public async Task ForgetThisComputerAsync(KnownAccount account, CancellationToken cancellationToken)
    {
        using var handler = createHandler(account.Profile.Server);
        using var server = AskOnly(account.Profile with { Share = null }, account.Password, handler);
        await server.ForgetComputerAsync(account.Profile.ComputerId, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Notes that Tidhold no longer keeps it. Another account may have taken its place meanwhile.</summary>
    public Task<SyncProfile?> NoteForgottenAsync(string main, KnownAccount account, CancellationToken cancellationToken) =>
        SyncProfile.UpdateAsync(places.ProfileFile(main), known => known.ComputerId == account.Profile.ComputerId ? known with { ComputerId = Guid.Empty } : known, cancellationToken);

    /// <summary>The computers Tidhold keeps, before the account is linked here. Null when the server cannot tell.</summary>
    public async Task<(IReadOnlyList<SavedComputer>? Computers, LinkProblem? Problem)> ReadComputersAsync(string server, string userName, string password, CancellationToken cancellationToken)
    {
        var (address, problem) = SyncProfile.ReadServer(server);
        if (address is null)
        {
            return (null, problem);
        }

        using var handler = createHandler(address);
        using var asked = AskOnly(new SyncProfile(address, userName, string.Empty, string.Empty), password, handler);
        return (await asked.ReadComputersAsync(cancellationToken).ConfigureAwait(false), null);
    }

    /// <summary>Forgets a computer that is gone, before the account is linked here.</summary>
    public async Task ForgetComputerAsync(string server, string userName, string password, Guid id, CancellationToken cancellationToken)
    {
        if (SyncProfile.ReadServer(server).Server is not { } address)
        {
            return;
        }

        using var handler = createHandler(address);
        using var asked = AskOnly(new SyncProfile(address, userName, string.Empty, string.Empty), password, handler);
        await asked.ForgetComputerAsync(id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Links the folders of another computer, or of this one before it was installed anew. Each is compared as a new one: a
    /// file is never deleted, and both versions are kept when they differ. A folder that cannot be linked does not stop the others.
    /// </summary>
    /// <param name="main">Name of the main link.</param>
    /// <param name="server">Address of the server.</param>
    /// <param name="userName">User name in Tidhold.</param>
    /// <param name="password">App password.</param>
    /// <param name="folders">The folders to link.</param>
    /// <param name="cancellationToken">Gives up the attempt.</param>
    /// <param name="leftAside">The other folders of that computer, which the user does not want here.</param>
    /// <returns>Why the account cannot be used, or the folders that were left.</returns>
    public async Task<(LinkProblem? Problem, IReadOnlyList<NotRestored> Left)> RestoreAsync(string main, string server, string userName, string password, IReadOnlyList<SavedFolder> folders, CancellationToken cancellationToken, IReadOnlyList<SavedFolder>? leftAside = null)
    {
        var (account, refused) = await ReadAccountAsync(main, server, userName, password, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return (refused, []);
        }

        var left = new List<NotRestored>();
        try
        {
            // The password last: with the link, whatever stops here clears both.
            await account.SaveAsync(places.ProfileFile(main), cancellationToken).ConfigureAwait(false);
            await KeepPasswordAsync(main, password, cancellationToken).ConfigureAwait(false);

            // The main link goes first: the others take their folders from it.
            var all = new RestoredFolders(account, [.. folders.Select(folder => folder.Complete()).OrderBy(folder => folder.IsMain ? 0 : 1)], [.. (leftAside ?? []).Select(folder => folder.Complete())]);
            var linked = new List<(string Name, SavedFolder Folder)>();
            foreach (var folder in all.Wanted)
            {
                try
                {
                    var (name, problem) = await RestoreAsync(main, folder, all.Kept(folder), cancellationToken).ConfigureAwait(false);
                    if (name is null)
                    {
                        left.Add(new NotRestored(folder.Folder ?? string.Empty, problem, null));
                    }
                    else
                    {
                        linked.Add((name, folder));
                    }
                }
                catch (Exception exception) when (ExpectedFailure.Is(exception))
                {
                    left.Add(new NotRestored(folder.Folder ?? string.Empty, null, exception));
                }
            }

            // A folder that has its own link is left to it, as for any other: the user may remove that link one day.
            foreach (var (name, folder) in linked)
            {
                var released = all.Kept(folder).Except(all.Kept(folder, [.. linked.Select(link => link.Folder)]), StringComparer.OrdinalIgnoreCase).Except(folder.Excluded ?? [], StringComparer.OrdinalIgnoreCase).ToList();
                await SyncProfile.UpdateAsync(places.ProfileFile(name), known => known with { ExcludedFolders = [.. known.ExcludedFolders.Except(released, StringComparer.OrdinalIgnoreCase)] }, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            if (await IsLeftoverAsync(main, CancellationToken.None).ConfigureAwait(false))
            {
                // An account without a folder would be in the way of the next try.
                await DisconnectAsync(main, CancellationToken.None).ConfigureAwait(false);
            }
        }

        return (null, left);
    }

    private async Task<(string? Name, LinkProblem? Problem)> RestoreAsync(string main, SavedFolder folder, IEnumerable<string> kept, CancellationToken cancellationToken)
    {
        // The path of another system would be taken for one below the current folder.
        if (folder.Folder is not { Length: > 0 } path || !Path.IsPathFullyQualified(path))
        {
            return (null, new LinkProblem(LinkProblemKind.FolderMissing));
        }

        RemoteShare? share = null;
        if (folder.Share is { } id)
        {
            share = (await ReadSharesAsync(main, cancellationToken).ConfigureAwait(false)).FirstOrDefault(known => known.Id == id);
            if (share is null)
            {
                return (null, new LinkProblem(LinkProblemKind.ShareNotFound, folder.ShareLabel ?? string.Empty));
            }
        }

        var pair = new FolderPair(path, folder.RemoteFolder ?? string.Empty, folder.Files ?? [])
        {
            Excluded = [.. (folder.Excluded ?? []).Union(kept, StringComparer.OrdinalIgnoreCase)],
            Filters = new FilterChange(folder.ReadFilters(LocalNames.Of(settings)), []),
            HasSameChoices = folder.HasSameChoices,
            Share = share,
            First = FirstComparison.KeepsBoth,
        };
        if (folder is { IsMain: true, Share: null } && await LoadAsync(main, cancellationToken).ConfigureAwait(false) is { HasFolder: false } account)
        {
            var refusal = await TakeMainFolderAsync(main, account, pair with { Files = [] }, cancellationToken).ConfigureAwait(false);
            return (refusal is null ? main : null, refusal);
        }

        return await AddAsync(main, pair, cancellationToken).ConfigureAwait(false);
    }

    // An account without a folder, as after the main one was removed: every folder is then added in the same way.
    private async Task<(SyncProfile? Account, LinkProblem? Problem)> ReadAccountAsync(string main, string server, string userName, string password, CancellationToken cancellationToken)
    {
        var (address, problem) = SyncProfile.ReadServer(server);
        if (address is null)
        {
            return (null, problem);
        }

        if (File.Exists(places.ProfileFile(main)) && !await IsLeftoverAsync(main, cancellationToken).ConfigureAwait(false))
        {
            return (null, new LinkProblem(LinkProblemKind.AlreadyLinked, main));
        }

        var account = new SyncProfile(address, userName, string.Empty, Environment.MachineName);
        using var handler = createHandler(address);
        using var asked = AskOnly(account, password, handler);

        // It tells whether it knows the password, by an exception when it does not.
        await asked.ReadSharesAsync(cancellationToken).ConfigureAwait(false);
        return (account, null);
    }
}
