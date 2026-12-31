using System.Security.Cryptography;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Rounds;

/// <summary>
/// Runs one operation of a plan. It checks again, at the last moment and on both sides, what the plan was based on. An
/// operation whose basis changed does nothing and returns false: the next round decides again.
/// </summary>
internal sealed class SyncExecutor(SyncFolder folder, ISyncServer server, SyncDatabase database, SyncSettings settings, string computer, TimeProvider clock)
{
    // The oldest date the disks of both systems can hold.
    private static readonly DateTime FirstDate = new(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public async Task<bool> RunAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        // Before each operation: a disk can go away in the middle of a round, and what is written in its empty place would
        // look deleted once it is back.
        CheckFolder();
        try
        {
            return await ApplyAsync(operation, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file is not to blame when its whole folder went away.
            CheckFolder();
            throw;
        }
    }

    private Task<bool> ApplyAsync(SyncOperation operation, CancellationToken cancellationToken) =>
        operation.Action switch
        {
            SyncAction.Agree => Task.FromResult(AgreeOnFolder(operation.Path)),
            SyncAction.Forget => Task.FromResult(Forget(operation.Path)),
            SyncAction.CreateLocalFolder => Task.FromResult(CreateLocalFolder(operation.Path)),
            SyncAction.CreateRemoteFolder => CreateRemoteFolderAsync(operation.Path, cancellationToken),
            SyncAction.Upload => UploadAsync(operation, cancellationToken),
            SyncAction.Download => DownloadAsync(operation, cancellationToken),
            SyncAction.Reconcile => ReconcileAsync(operation, cancellationToken),
            SyncAction.DeleteLocal => DeleteLocalAsync(operation, cancellationToken),
            SyncAction.MoveRemote => MoveRemoteAsync(operation, cancellationToken),
            SyncAction.MoveLocal => MoveLocalAsync(operation, cancellationToken),
            SyncAction.DeleteRemote => DeleteRemoteAsync(operation, cancellationToken),
            SyncAction.Restore => RestoreAsync(operation, cancellationToken),
            SyncAction.MoveBack => MoveBackAsync(operation, cancellationToken),
            _ => Task.FromResult(SetLocalAside(operation.Path)),
        };

    /// <summary>Stops the round unless the folder is the one that was synchronised.</summary>
    public void CheckFolder()
    {
        if (!Directory.Exists(folder.Root) || database.FolderIdentity is not { } identity || ReadIdentity() is not { } held)
        {
            throw new FolderUnavailableException($"The folder {folder.Root} is not the one that was synchronised: its disk is absent, or it was emptied or replaced.");
        }

        if (!Same(held, identity))
        {
            // Another synchronisation program copied the whole folder, with what this one keeps in it.
            throw new FolderUnavailableException($"The folder {folder.Root} has the mark of another computer. Link it again, or take it back in the application.") { IsOfAnother = true };
        }
    }

    // A disk that has just gone may still show its files and fail to read them.
    private string? ReadIdentity()
    {
        try
        {
            return folder.ReadIdentity();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new FolderUnavailableException($"The folder {folder.Root} cannot be read: its disk may have gone away.", exception);
        }
    }

    private bool AgreeOnFolder(string path)
    {
        database.Agree(path, new AgreedEntry(EntryKind.Folder));
        return true;
    }

    private bool Forget(string path)
    {
        database.Forget(path);
        return true;
    }

    private bool CreateLocalFolder(string path)
    {
        folder.CreateFolder(path);
        return AgreeOnFolder(path);
    }

    private async Task<bool> CreateRemoteFolderAsync(string path, CancellationToken cancellationToken)
    {
        if (!await server.CreateFolderAsync(path, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        database.Agree(path, new AgreedEntry(EntryKind.Folder), wroteRemote: true);
        return true;
    }

    private async Task<bool> UploadAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        var file = new FileInfo(folder.FullPathOf(operation.Path));
        if (!Same(folder.CurrentStamp(operation.Path), operation.Stamp) || !IsSettled(file))
        {
            return false;
        }

        var hash = await HashOfAsync(file.FullName, cancellationToken).ConfigureAwait(false);
        if (await server.UploadAsync(operation.Path, file, operation.Tag, cancellationToken).ConfigureAwait(false) is not { } tag)
        {
            return false;
        }

        // A file written meanwhile may have gone half changed. Without a stamp it differs from any file, even from itself put
        // back as it was, and is sent again.
        var agreed = SyncFolder.IsUnchanged(file.FullName, operation.Stamp) ? new AgreedEntry(EntryKind.File, operation.Stamp, tag, hash) : new AgreedEntry(EntryKind.File, string.Empty, tag, string.Empty);
        database.Agree(operation.Path, agreed, wroteRemote: true);
        return true;
    }

    private async Task<bool> DownloadAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        if (!Same(folder.CurrentStamp(operation.Path), operation.Stamp))
        {
            return false;
        }

        var incoming = folder.NewIncomingFile();
        try
        {
            return await FetchAsync(operation, incoming, cancellationToken).ConfigureAwait(false)
                && await PlaceAsync(operation, incoming, operation.Stamp, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Discard(incoming);
        }
    }

    // A protected file was changed here, or is gone. A program that only gave it another date changed nothing.
    private async Task<bool> RestoreAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        if (operation.Stamp.Length > 0)
        {
            var file = new FileInfo(folder.FullPathOf(operation.Path));
            if (!Same(folder.CurrentStamp(operation.Path), operation.Stamp) || !IsSettled(file))
            {
                return false;
            }

            if (database.ReadEntry(operation.Path).Agreed is { Hash.Length: > 0 } agreed
                && Same(await HashOfAsync(file.FullName, cancellationToken).ConfigureAwait(false), agreed.Hash)
                && SyncFolder.IsUnchanged(file.FullName, operation.Stamp))
            {
                database.Agree(operation.Path, agreed with { Stamp = operation.Stamp, Tag = operation.Tag });
                return true;
            }
        }

        return await DownloadAsync(operation, cancellationToken).ConfigureAwait(false);
    }

    private static void Discard(string incoming)
    {
        try
        {
            File.Delete(incoming);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Its disk went away, or another program reads it. The next start cleans this folder, and an exception here would
            // hide the one that says what really happened.
        }
    }

    // Both sides have a file neither knew of. The same content is agreed on. Otherwise the computer's one takes another name,
    // the server's one takes this name, and the next plan sends the first.
    private async Task<bool> ReconcileAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        var path = folder.FullPathOf(operation.Path);
        if (!Same(folder.CurrentStamp(operation.Path), operation.Stamp) || !IsSettled(new FileInfo(path)))
        {
            return false;
        }

        // Two copies of the same disk, on the first synchronisation: comparing them moves no content.
        if (await server.CompareAsync(operation.Path, operation.Tag, new FileInfo(path), cancellationToken).ConfigureAwait(false) is { } same)
        {
            if (!SyncFolder.IsUnchanged(path, operation.Stamp))
            {
                return false;
            }

            database.Agree(operation.Path, new AgreedEntry(EntryKind.File, operation.Stamp, operation.Tag, same));
            return true;
        }

        var incoming = folder.NewIncomingFile();
        try
        {
            if (!await FetchAsync(operation, incoming, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            if (await HaveSameContentAsync(path, incoming, cancellationToken).ConfigureAwait(false))
            {
                if (!SyncFolder.IsUnchanged(path, operation.Stamp))
                {
                    // Written during the download or the comparison: what was compared may be neither version.
                    return false;
                }

                var hash = await HashOfAsync(incoming, cancellationToken).ConfigureAwait(false);
                database.Agree(operation.Path, new AgreedEntry(EntryKind.File, operation.Stamp, operation.Tag, hash));
                return true;
            }

            folder.CopyRights(operation.Path, incoming);
            if (operation.IsServerRight)
            {
                // The older version goes to the trash, unless it was written meanwhile.
                return await PlaceAsync(operation, incoming, operation.Stamp, cancellationToken).ConfigureAwait(false);
            }

            folder.SetAside(operation.Path, computer);
            return await PlaceAsync(operation, incoming, expected: string.Empty, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Discard(incoming);
        }
    }

    private async Task<bool> DeleteLocalAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        // The one question that matters most: is it really gone there?
        if ((await server.ReadEntryAsync(operation.Path, cancellationToken).ConfigureAwait(false)).Kind != EntryKind.Missing)
        {
            return false;
        }

        // A file has a stamp, a folder has none.
        var deleted = operation.Stamp.Length > 0 ? folder.MoveToTrash(operation.Path, operation.Stamp) : folder.MoveEmptyFolderToTrash(operation.Path);
        return deleted && Forget(operation.Path);
    }

    private async Task<bool> DeleteRemoteAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        if (folder.Holds(operation.Path))
        {
            return false;
        }

        // The deletion of a folder takes all it holds. It must hold nothing, not even what could not be listed.
        if (operation.Tag.Length == 0
            && await server.ReadTreeAsync(operation.Path, cancellationToken).ConfigureAwait(false) is not { IsComplete: true, Entries.Count: 0 })
        {
            return false;
        }

        if (!await server.DeleteAsync(operation.Path, operation.Tag, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        database.Forget(operation.Path, wroteRemote: true);
        return true;
    }

    // Renamed on the computer. Whatever stands at the new path on the server stays, and the next round decides again.
    private async Task<bool> MoveRemoteAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        var isInPlace = operation.Stamp.Length > 0 ? Same(folder.CurrentStamp(operation.Path), operation.Stamp) : Directory.Exists(folder.FullPathOf(operation.Path));
        if (!isInPlace || folder.Holds(operation.From))
        {
            return false;
        }

        if (!await IsSameContentAsync(operation, cancellationToken).ConfigureAwait(false))
        {
            // Something else with the same length and date. It is sent as new, and the next round deletes the old one.
            if (operation.Stamp.Length > 0 && !IsSettled(new FileInfo(folder.FullPathOf(operation.Path))))
            {
                return false;
            }

            var isSent = operation.Stamp.Length > 0
                ? await UploadAsync(operation with { Action = SyncAction.Upload, Tag = string.Empty, From = string.Empty }, cancellationToken).ConfigureAwait(false)
                : await CreateRemoteFolderAsync(operation.Path, cancellationToken).ConfigureAwait(false);
            if (!isSent)
            {
                // Something has that name there. Without this, the same move would be planned and refused for ever.
                database.ForgetAgreedBelow(operation.From);
            }

            return false;
        }

        if (!await server.MoveAsync(operation.From, operation.Path, operation.Tag, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        database.Move(operation.From, operation.Path);
        return true;
    }

    // A protected entry has another name here. The server never knew of it, so that both agree again once it is undone.
    private async Task<bool> MoveBackAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        var isFile = operation.Stamp.Length > 0;
        var isInPlace = isFile ? Same(folder.CurrentStamp(operation.From), operation.Stamp) : Directory.Exists(folder.FullPathOf(operation.From));
        if (!isInPlace || folder.Holds(operation.Path))
        {
            return false;
        }

        // The same place under another case: whatever it holds now, it is what the next round has to look at.
        if (string.Equals(operation.From, operation.Path, StringComparison.OrdinalIgnoreCase) && Path.Exists(folder.FullPathOf(operation.Path)))
        {
            return folder.Move(operation.From, operation.Path);
        }

        if (await IsSameContentAsync(operation with { Path = operation.From, From = operation.Path }, cancellationToken).ConfigureAwait(false))
        {
            return folder.Move(operation.From, operation.Path);
        }

        // Something else with the same length and date, which stays where it is. The next round finds it new, and is asked for.
        _ = isFile ? await DownloadAsync(operation with { Stamp = string.Empty }, cancellationToken).ConfigureAwait(false) : CreateLocalFolder(operation.Path);
        return false;
    }

    // Renamed on the server. What was changed here since the plan stops it, and the next round decides again.
    private async Task<bool> MoveLocalAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        if ((await server.ReadEntryAsync(operation.From, cancellationToken).ConfigureAwait(false)).Kind != EntryKind.Missing)
        {
            return false;
        }

        var target = await server.ReadEntryAsync(operation.Path, cancellationToken).ConfigureAwait(false);
        var isThere = operation.Stamp.Length > 0 ? target.Kind == EntryKind.File && Same(target.Tag, operation.Tag) : target.Kind == EntryKind.Folder;
        var isUntouched = operation.Stamp.Length > 0
            ? Same(folder.CurrentStamp(operation.From), operation.Stamp)
            : database.ReadAgreedAtOrBelow(operation.From)
                .Where(entry => entry.Value.Kind == EntryKind.File)
                .All(entry => Same(folder.CurrentStamp(entry.Key), entry.Value.Stamp));
        if (!isThere || !isUntouched || !folder.Move(operation.From, operation.Path))
        {
            return false;
        }

        CheckFolder();
        database.MoveHere(operation.From, operation.Path);
        return true;
    }

    // Whether every file agreed on at the old path stands at the new one with the same content.
    private async Task<bool> IsSameContentAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        foreach (var (path, agreed) in database.ReadAgreedAtOrBelow(operation.From).Where(entry => entry.Value.Kind == EntryKind.File))
        {
            var moved = folder.FullPathOf(operation.Path + path[operation.From.Length..]);
            if (!File.Exists(moved) || !Same(await HashOfAsync(moved, cancellationToken).ConfigureAwait(false), agreed.Hash))
            {
                return false;
            }
        }

        return true;
    }

    private bool SetLocalAside(string path)
    {
        folder.SetAside(path, computer);
        database.ForgetAgreedBelow(path);
        return true;
    }

    private async Task<bool> FetchAsync(SyncOperation operation, string incoming, CancellationToken cancellationToken)
    {
        if (await server.DownloadAsync(operation.Path, operation.Tag, incoming, cancellationToken).ConfigureAwait(false) is not { } entry)
        {
            return false;
        }

        // A date no disk can hold is left out: the file matters more.
        if (entry.ModifiedAt is { } date && date.UtcDateTime >= FirstDate && date.UtcDateTime <= clock.GetUtcNow().UtcDateTime.AddYears(1))
        {
            File.SetLastWriteTimeUtc(incoming, date.UtcDateTime);
        }

        return true;
    }

    private async Task<bool> PlaceAsync(SyncOperation operation, string incoming, string expected, CancellationToken cancellationToken)
    {
        var hash = await HashOfAsync(incoming, cancellationToken).ConfigureAwait(false);
        if (folder.Place(incoming, operation.Path, expected) is not { } stamp)
        {
            return false;
        }

        // Its disk may have gone away since the check above: the file is then in the wrong place, and must not be agreed on.
        CheckFolder();
        database.Agree(operation.Path, new AgreedEntry(EntryKind.File, stamp, operation.Tag, hash));
        return true;
    }

    private async Task<string> HashOfAsync(string file, CancellationToken cancellationToken)
    {
        var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (stream.ConfigureAwait(false))
        {
            using var rented = new RentedBuffer(settings.TransferBufferBytes);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            while (await stream.ReadAsync(rented.Memory, cancellationToken).ConfigureAwait(false) is > 0 and var read)
            {
                hash.AppendData(rented.Memory.Span[..read]);
            }

            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
    }

    private bool IsSettled(FileInfo file)
    {
        var age = clock.GetUtcNow().UtcDateTime - file.LastWriteTimeUtc;

        // A date far in the future proves nothing: waiting for it could take years. One just ahead is a disk that rounds up.
        return age >= settings.SettleTime || age < -settings.SettleTime;
    }

    private async Task<bool> HaveSameContentAsync(string left, string right, CancellationToken cancellationToken)
    {
        var length = new FileInfo(left).Length;
        if (length != new FileInfo(right).Length)
        {
            return false;
        }

        // Nothing to read, and a program that keeps its new file open would refuse it.
        if (length == 0)
        {
            return true;
        }

        var first = new FileStream(left, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.Asynchronous);
        await using (first.ConfigureAwait(false))
        {
            var second = new FileStream(right, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.Asynchronous);
            await using (second.ConfigureAwait(false))
            {
                using var firstBuffer = new RentedBuffer(settings.TransferBufferBytes);
                using var secondBuffer = new RentedBuffer(settings.TransferBufferBytes);
                var buffers = (First: firstBuffer.Memory, Second: secondBuffer.Memory);
                int read;
                do
                {
                    read = await first.ReadAtLeastAsync(buffers.First, buffers.First.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    var other = await second.ReadAtLeastAsync(buffers.Second, buffers.Second.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
                    if (!buffers.First.Span[..read].SequenceEqual(buffers.Second.Span[..other]))
                    {
                        return false;
                    }
                }
                while (read == buffers.First.Length);

                // Both ended at the same place: a file cut short meanwhile is not taken for the whole one.
                return true;
            }
        }
    }

    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.Ordinal);
}
