namespace Tidhold.Ctl.Backups;

/// <summary>Counts of a folder put back: files written from the copy, files already equal, entries set aside.</summary>
internal sealed record TreeRestoreResult(long Restored, long Unchanged, long SetAside);

/// <summary>
/// Puts a folder of a copy back in place (ADR 0050). Only what differs moves: a file equal in size and date to its copy
/// stays, and whatever the copy does not have, or has in another version, goes to the aside folder at the same relative
/// path, on the same disk, so that a restore of a large photo library needs room only for what changed. Links are never
/// followed, in the copy or in place: one in place is set aside, one in the copy is left out.
/// </summary>
internal static class TreeRestorer
{
    /// <summary>Puts the folder of a copy back over the folder in place and counts what moved.</summary>
    /// <param name="copy">The folder in the copy.</param>
    /// <param name="target">The folder in place, which exists.</param>
    /// <param name="aside">Where what is replaced goes, created when first needed.</param>
    /// <param name="cancellationToken">Stops between two files. What is done stays done, and the aside keeps what it replaced.</param>
    public static async Task<TreeRestoreResult> RestoreAsync(string copy, string target, string aside, CancellationToken cancellationToken)
    {
        var counts = new Counts();
        SetAsideExtras(copy, target, aside, isRoot: true, counts, cancellationToken);
        await BringBackAsync(copy, target, aside, counts, cancellationToken).ConfigureAwait(false);
        return new TreeRestoreResult(counts.Restored, counts.Unchanged, counts.SetAside);
    }

    // First pass, in place: anything the copy does not hold in the same form leaves for the aside folder.
    private static void SetAsideExtras(string copy, string target, string aside, bool isRoot, Counts counts, CancellationToken cancellationToken)
    {
        foreach (var entry in new DirectoryInfo(target).EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (isRoot && entry.Name.StartsWith(BackupLayout.AsidePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var counterpart = Path.Combine(copy, entry.Name);
            var inCopy = new FileInfo(counterpart);
            var kept = entry.LinkTarget is null && inCopy.LinkTarget is null && (entry is DirectoryInfo ? Directory.Exists(counterpart) : inCopy.Exists);
            if (!kept)
            {
                MoveAside(entry, Path.Combine(aside, entry.Name), counts);
            }
            else if (entry is DirectoryInfo)
            {
                SetAsideExtras(counterpart, entry.FullName, Path.Combine(aside, entry.Name), isRoot: false, counts, cancellationToken);
            }
        }
    }

    // Second pass, from the copy: every file missing or different in place is written from the copy.
    private static async Task BringBackAsync(string copy, string target, string aside, Counts counts, CancellationToken cancellationToken)
    {
        foreach (var entry in new DirectoryInfo(copy).EnumerateFileSystemInfos())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (entry.LinkTarget is not null)
            {
                continue;
            }

            var inPlace = Path.Combine(target, entry.Name);
            if (entry is DirectoryInfo folder)
            {
                OwnerOnlyFiles.CreateDirectory(inPlace);
                await BringBackAsync(folder.FullName, inPlace, Path.Combine(aside, entry.Name), counts, cancellationToken).ConfigureAwait(false);
            }
            else if (entry is FileInfo file)
            {
                await BringBackFileAsync(file, inPlace, Path.Combine(aside, entry.Name), counts, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task BringBackFileAsync(FileInfo file, string inPlace, string aside, Counts counts, CancellationToken cancellationToken)
    {
        var current = new FileInfo(inPlace);
        if (current.Exists && current.Length == file.Length && current.LastWriteTimeUtc == file.LastWriteTimeUtc)
        {
            counts.Unchanged++;
            return;
        }

        // Written whole beside it first: a full disk or a power cut leaves the file that was there, never half of the restored one.
        var restoring = Path.Combine(Path.GetDirectoryName(inPlace) ?? string.Empty, $".{Guid.NewGuid():N}.restoring");
        try
        {
            await WriteAsync(file, restoring, cancellationToken).ConfigureAwait(false);
            if (current.Exists)
            {
                MoveAside(current, aside, counts);
            }

            File.Move(restoring, inPlace);
        }
        finally
        {
            File.Delete(restoring);
        }

        counts.Restored++;
    }

    private static async Task WriteAsync(FileInfo file, string restoring, CancellationToken cancellationToken)
    {
        var reader = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (reader.ConfigureAwait(false))
        {
            var writer = OwnerOnlyFiles.CreateNew(restoring);
            await using (writer.ConfigureAwait(false))
            {
                await reader.CopyToAsync(writer, cancellationToken).ConfigureAwait(false);
            }
        }

        File.SetLastWriteTimeUtc(restoring, file.LastWriteTimeUtc);
    }

    private static void MoveAside(FileSystemInfo entry, string aside, Counts counts)
    {
        OwnerOnlyFiles.CreateDirectory(Path.GetDirectoryName(aside) ?? aside);
        // A rename moves a link itself, never what it points to.
        if (entry is DirectoryInfo)
        {
            Directory.Move(entry.FullName, aside);
        }
        else
        {
            File.Move(entry.FullName, aside);
        }

        counts.SetAside++;
    }

    private sealed class Counts
    {
        public long Restored { get; set; }

        public long Unchanged { get; set; }

        public long SetAside { get; set; }
    }
}
