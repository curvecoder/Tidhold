namespace Tidhold.Ctl.Backups;

/// <summary>
/// Copies a folder, or a single file, into a copy (ADR 0050). A file whose size and date match its copy in the previous
/// copy is linked to it instead: the new copy is complete and can be browsed as plain files, but only the changed files
/// take room. The tree is read one folder at a time, so memory does not grow with the number of files. Links found in the
/// data are counted and never followed. The folder itself may be one: the server accepts it, and a copy without it would lose
/// all it holds.
/// </summary>
internal sealed class TreeCopier(IFileLinker linker)
{
    /// <summary>Copies <paramref name="source"/> to <paramref name="target"/>, which must not exist yet.</summary>
    /// <param name="source">A folder or a file. Nothing is copied when it does not exist.</param>
    /// <param name="target">Where the copy goes.</param>
    /// <param name="previous">The same folder or file in the previous copy, or null for a first copy.</param>
    /// <param name="sample">Receives each copied file, for the check.</param>
    /// <param name="problems">Receives the files that could not be read or written.</param>
    /// <param name="cancellationToken">Stops the copy between two files, and during a large one.</param>
    public async Task<BackupTotals> CopyAsync(string source, string target, string? previous, FileSample sample, ProblemList problems, CancellationToken cancellationToken)
    {
        var walk = new Walk(sample, problems);
        var info = new FileInfo(source);
        if (info.LinkTarget is not null)
        {
            source = info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? source;
            info = new FileInfo(source);
            if (!info.Exists && !Directory.Exists(source))
            {
                problems.Add($"{source} could not be read: a link leads there, and nothing is there.");
                return walk.Totals;
            }
        }

        if (Directory.Exists(source))
        {
            await CopyFolderAsync(new DirectoryInfo(source), target, previous, isRoot: true, walk, cancellationToken).ConfigureAwait(false);
        }
        else if (info.Exists)
        {
            OwnerOnlyFiles.CreateDirectory(Path.GetDirectoryName(target) ?? target);
            await CopyFileAsync(info, target, previous, walk, cancellationToken).ConfigureAwait(false);
        }

        return walk.Totals;
    }

    private async Task CopyFolderAsync(DirectoryInfo source, string target, string? previous, bool isRoot, Walk walk, CancellationToken cancellationToken)
    {
        OwnerOnlyFiles.CreateDirectory(target);
        IEnumerator<FileSystemInfo> entries;
        try
        {
            entries = source.EnumerateFileSystemInfos().GetEnumerator();
        }
        catch (DirectoryNotFoundException) when (!isRoot)
        {
            // The folder was deleted since its parent was listed, as a file can be.
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            walk.Problems.Add($"{source.FullName} could not be read: {exception.Message}");
            return;
        }

        using (entries)
        {
            while (Next(entries, source, walk))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = entries.Current;
                if (isRoot && entry.Name.StartsWith(BackupLayout.AsidePrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                if (entry.LinkTarget is not null)
                {
                    walk.SkippedLinks++;
                    continue;
                }

                var to = Path.Combine(target, entry.Name);
                var before = previous is null ? null : Path.Combine(previous, entry.Name);
                if (entry is DirectoryInfo folder)
                {
                    await CopyFolderAsync(folder, to, before, isRoot: false, walk, cancellationToken).ConfigureAwait(false);
                }
                else if (entry is FileInfo file)
                {
                    await CopyFileAsync(file, to, before, walk, cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    // A folder the server is changing can fail half-way through its listing: the files read so far are kept.
    private static bool Next(IEnumerator<FileSystemInfo> entries, DirectoryInfo folder, Walk walk)
    {
        try
        {
            return entries.MoveNext();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            walk.Problems.Add($"{folder.FullName} could not be read to the end: {exception.Message}");
            return false;
        }
    }

    private async Task CopyFileAsync(FileInfo source, string target, string? previous, Walk walk, CancellationToken cancellationToken)
    {
        var length = 0L;
        DateTime written;
        try
        {
            (length, written) = (source.Length, source.LastWriteTimeUtc);
        }
        catch (FileNotFoundException)
        {
            // Deleted since the folder was listed. The server keeps running during the backup: this copy describes a moment
            // when the file was already gone.
            return;
        }

        if (previous is not null && IsUnchanged(previous, length, written) && linker.TryLink(previous, target))
        {
            walk.Count(length, copied: false);
            walk.Sample.Offer(new SampledFile(source.FullName, target, length, written, IsLinked: true));
            return;
        }

        try
        {
            var reader = new FileStream(source.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (reader.ConfigureAwait(false))
            {
                var writer = OwnerOnlyFiles.CreateNew(target, readOnly: !OwnerOnlyFiles.IsWritableByOwner(source.FullName));
                await using (writer.ConfigureAwait(false))
                {
                    await reader.CopyToAsync(writer, cancellationToken).ConfigureAwait(false);
                }
            }

            File.SetLastWriteTimeUtc(target, written);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException && !File.Exists(source.FullName))
        {
            // Deleted meanwhile, as above.
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The file is left out of this copy and named in its problems, which fail the check: the copy is incomplete.
            File.Delete(target);
            walk.Problems.Add($"{source.FullName} could not be copied: {exception.Message}");
            return;
        }

        walk.Count(length, copied: true);
        walk.Sample.Offer(new SampledFile(source.FullName, target, length, written, IsLinked: false));
    }

    private static bool IsUnchanged(string previous, long length, DateTime written)
    {
        var before = new FileInfo(previous);
        return before.Exists && before.LinkTarget is null && before.Length == length && before.LastWriteTimeUtc == written;
    }

    private sealed class Walk(FileSample sample, ProblemList problems)
    {
        private long _files;
        private long _bytes;
        private long _copiedFiles;
        private long _copiedBytes;
        private long _linkedFiles;

        public FileSample Sample => sample;

        public ProblemList Problems => problems;

        public long SkippedLinks { get; set; }

        public BackupTotals Totals => new(_files, _bytes, _copiedFiles, _copiedBytes, _linkedFiles, SkippedLinks);

        public void Count(long length, bool copied)
        {
            _files++;
            _bytes += length;
            if (copied)
            {
                _copiedFiles++;
                _copiedBytes += length;
            }
            else
            {
                _linkedFiles++;
            }
        }
    }
}
