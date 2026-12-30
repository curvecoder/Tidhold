using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>
/// Keeps shares and public links on their file or folder when an entry of a home is moved or deleted, through any space
/// (ADRs 0009, 0010 and 0028), and folder-limited app passwords on their folder when it moves, detached when it goes (ADR 0044). Paths are compared the way the file system compares names, so that an entry Windows sees as the
/// same one is followed.
/// </summary>
internal sealed class HomePathFollower(TidholdDbContext database, FileVersionStore versions, FileLockStore locks, FileReplaceGate gate, Sync.FileChangeJournal journal, ShareEndRecorder ends)
{
    // No path of a home starts with a slash, so this never waits for the replace of a file.
    private const string WholeHome = "/";

    private static StringComparison NameComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>
    /// Waits for the other moves, deletions and new shares or links of the home, then holds them until the returned object is
    /// disposed. The disk and the database change one after the other: a share made between the two would be refused or lost,
    /// and one left on a free path would go to the next entry of that name. Take it before the checks on the disk, never twice.
    /// </summary>
    public Task<IDisposable> HoldAsync(Guid ownerId, CancellationToken cancellationToken) => gate.EnterAsync(ownerId, WholeHome, cancellationToken);

    /// <summary>
    /// The same as <see cref="HoldAsync(Guid, CancellationToken)"/>, for a change that puts an entry at <paramref name="target"/>:
    /// also waits for a replace of that file, which leaves its path empty for a moment. The file comes first, everywhere.
    /// </summary>
    public async Task<IDisposable> HoldAsync(Guid ownerId, string target, CancellationToken cancellationToken)
    {
        var file = await versions.HoldAsync(ownerId, target, cancellationToken).ConfigureAwait(false);
        try
        {
            return new TwoHolds(await HoldAsync(ownerId, cancellationToken).ConfigureAwait(false), file);
        }
        catch (OperationCanceledException)
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>Rewrites the path of the shares and links at or below <paramref name="from"/>.</summary>
    public async Task FollowMoveAsync(Guid ownerId, string from, string to, CancellationToken cancellationToken)
    {
        // A lock names a place, not an entry: the client that held it locks the new place again if it needs to (RFC 4918 7.5).
        locks.Forget(ownerId, from);
        foreach (var share in await SharesAtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false))
        {
            share.Path = to + share.Path[from.Length..];
        }

        foreach (var link in await LinksAtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false))
        {
            link.Path = to + link.Path[from.Length..];
        }

        // An app password limited to a folder stays on it, so a renamed folder keeps syncing with the same password (ADR 0044).
        foreach (var password in await AppPasswordsAtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false))
        {
            password.Folder = to + password.Folder?[from.Length..];
        }

        await FollowProtectionAsync(ownerId, from, to, cancellationToken).ConfigureAwait(false);

        // Versions follow their file, so that a renamed file keeps its history (ADR 0028).
        foreach (var version in await VersionsAtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false))
        {
            version.Path = to + version.Path[from.Length..];
        }

        await database.SaveIgnoringGoneRowsAsync(cancellationToken).ConfigureAwait(false);
        await journal.RecordMoveAsync(ownerId, from, to).ConfigureAwait(false);
    }

    /// <summary>
    /// Removes the shares, with their grants, the links and the versions at or below an entry that is deleted or replaced, and
    /// detaches the app passwords limited to a folder there. The activity tells who lost a share (ADR 0078).
    /// </summary>
    /// <param name="ownerId">Account the home belongs to.</param>
    /// <param name="removed">Path of the entry that is gone.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <param name="actorId">Who deleted the entry, or null when it was only found missing.</param>
    public async Task ForgetAsync(Guid ownerId, string removed, CancellationToken cancellationToken, Guid? actorId = null)
    {
        locks.Forget(ownerId, removed);
        var shares = await SharesAtOrBelowAsync(ownerId, removed, cancellationToken).ConfigureAwait(false);
        var reach = await ends.ReadAsync([.. shares.Select(share => share.Id)]).ConfigureAwait(false);
        database.Shares.RemoveRange(shares);
        database.PublicLinks.RemoveRange(await LinksAtOrBelowAsync(ownerId, removed, cancellationToken).ConfigureAwait(false));

        database.ProtectedFolders.RemoveRange(await ProtectedAtOrBelowAsync(ownerId, removed, cancellationToken).ConfigureAwait(false));

        // Whatever comes to the same path later, a new folder or one moved over it, was never given to the device (ADR 0044).
        foreach (var password in await AppPasswordsAtOrBelowAsync(ownerId, removed, cancellationToken).ConfigureAwait(false))
        {
            password.FolderDetached = true;
        }

        await database.SaveIgnoringGoneRowsAsync(cancellationToken).ConfigureAwait(false);
        await ends.RecordDeletedAsync(reach, actorId).ConfigureAwait(false);

        // The versions of a file that is gone must not show on a new file of the same name, which another user may read (ADR 0028).
        var gone = await VersionsAtOrBelowAsync(ownerId, removed, cancellationToken).ConfigureAwait(false);
        if (gone.Count > 0)
        {
            await versions.ForgetAllAsync(gone).ConfigureAwait(false);
        }

        await journal.RecordRemovalAsync(ownerId, removed).ConfigureAwait(false);
    }

    /// <summary>
    /// Removes the share of a single file left on a path where a new file is about to come: the file it named was removed outside
    /// Tidhold, and the new one was never shared (ADR 0066). One indexed read, cheap enough for every new file. The caller
    /// holds the home: a move in progress may have taken the file away already and be about to rewrite the path of its share.
    /// </summary>
    public async Task ForgetFileShareAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var gone = await FileSharesAtAsync(ownerId, path, cancellationToken).ConfigureAwait(false);
        if (gone.Count > 0)
        {
            locks.ForgetOthers(ownerId, path);
            var reach = await ends.ReadAsync(gone).ConfigureAwait(false);
            if (await database.Shares.Where(share => gone.Contains(share.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false) > 0)
            {
                await ends.RecordDeletedAsync(reach, actorId: null).ConfigureAwait(false);
            }
        }
    }

    private async Task<List<Guid>> FileSharesAtAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var shares = database.Shares.AsNoTracking().Where(share => share.OwnerId == ownerId && share.IsFile);
        if (NameComparison == StringComparison.Ordinal)
        {
            shares = shares.Where(share => share.Path == path);
        }

        var found = await shares.Select(share => new { share.Id, share.Path }).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. found.Where(share => string.Equals(share.Path, path, NameComparison)).Select(share => share.Id)];
    }

    // An account may hold many versions: on Linux, whose names compare exactly, the database picks them. Windows compares in memory.
    private async Task<List<FileVersion>> VersionsAtOrBelowAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var owned = database.FileVersions.Where(version => version.OwnerId == ownerId);
        if (NameComparison == StringComparison.Ordinal)
        {
            var below = path + "/";
            owned = owned.Where(version => version.Path == path || version.Path.StartsWith(below));
        }

        var found = await owned.ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. found.Where(version => IsAtOrBelow(version.Path, path))];
    }

    // A user owns few shares and links. Comparing in memory keeps the file system's rule in one place instead of in SQL collations.
    private async Task<List<Share>> SharesAtOrBelowAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var owned = await database.Shares.Where(share => share.OwnerId == ownerId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. owned.Where(share => IsAtOrBelow(share.Path, path))];
    }

    private async Task<List<Dav.AppPassword>> AppPasswordsAtOrBelowAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var limited = await database.AppPasswords.Where(password => password.UserId == ownerId && password.Folder != null).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. limited.Where(password => password.Folder is { } limit && IsAtOrBelow(limit, path))];
    }

    // Only an unlocked folder moves, and it stays protected at its new place. Inside another protected folder, that one's
    // protection takes over: two of them would have to be unlocked for the same files (ADR 0076).
    private async Task FollowProtectionAsync(Guid ownerId, string from, string to, CancellationToken cancellationToken)
    {
        var moved = await ProtectedAtOrBelowAsync(ownerId, from, cancellationToken).ConfigureAwait(false);
        if (moved.Count == 0)
        {
            return;
        }

        var others = await database.ProtectedFolders.AsNoTracking().Where(folder => folder.OwnerId == ownerId).Select(folder => folder.Path).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (others.Exists(path => !IsAtOrBelow(path, from) && IsAtOrBelow(to, path)))
        {
            database.ProtectedFolders.RemoveRange(moved);
            return;
        }

        foreach (var folder in moved)
        {
            folder.Path = to + folder.Path[from.Length..];
        }
    }

    private async Task<List<ProtectedFolder>> ProtectedAtOrBelowAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var owned = await database.ProtectedFolders.Where(folder => folder.OwnerId == ownerId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. owned.Where(folder => IsAtOrBelow(folder.Path, path))];
    }

    private async Task<List<PublicLink>> LinksAtOrBelowAsync(Guid ownerId, string path, CancellationToken cancellationToken)
    {
        var owned = await database.PublicLinks.Where(link => link.OwnerId == ownerId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. owned.Where(link => IsAtOrBelow(link.Path, path))];
    }

    private sealed class TwoHolds(IDisposable home, IDisposable file) : IDisposable
    {
        public void Dispose()
        {
            home.Dispose();
            file.Dispose();
        }
    }

    /// <summary>Whether a path of a home is <paramref name="folder"/> or something it holds, as the file system compares names.</summary>
    internal static bool IsAtOrBelow(string path, string folder) =>
        string.Equals(path, folder, NameComparison) || path.StartsWith(folder + "/", NameComparison);
}
