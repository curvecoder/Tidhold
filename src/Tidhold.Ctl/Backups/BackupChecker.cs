using System.Security.Cryptography;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Checks a new copy (ADR 0050): the copied database opened read-only passes <c>PRAGMA integrity_check</c>, and each
/// sampled file has the same SHA-256 hash as its source. A source changed since it was copied is not compared: the server
/// keeps running during the backup, and the next copy takes the new content.
/// </summary>
internal static class BackupChecker
{
    public static async Task<BackupCheck> CheckAsync(string database, FileSample sample, ProblemList problems, CancellationToken cancellationToken)
    {
        var integrity = BackupDatabase.CheckIntegrity(database);
        if (!BackupDatabase.IsHealthy(integrity))
        {
            problems.Add($"The copied database fails its integrity check: {integrity}");
        }

        var (compared, copiedAgain) = (0, 0);
        foreach (var file in sample.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var source = new FileInfo(file.Source);
            if (!source.Exists || source.Length != file.Length || source.LastWriteTimeUtc != file.LastWriteUtc)
            {
                continue;
            }

            compared++;
            if (await DiffersAsync(file, cancellationToken).ConfigureAwait(false) is not { } difference)
            {
                continue;
            }

            // The disk damaged the file of an older copy, which this one only links to. Linked again each time, it would make
            // every later backup fail its check. Copied anew, only the older copies keep the damage.
            if (file.IsLinked && await CopyAgainAsync(file, cancellationToken).ConfigureAwait(false))
            {
                copiedAgain++;
                continue;
            }

            problems.Add(difference);
        }

        var listed = problems.ToList();
        return new BackupCheck(problems.IsEmpty, integrity, compared, listed, problems.Count, copiedAgain);
    }

    private static async Task<string?> DiffersAsync(SampledFile file, CancellationToken cancellationToken)
    {
        try
        {
            var source = await HashAsync(file.Source, cancellationToken).ConfigureAwait(false);
            var copy = await HashAsync(file.Copy, cancellationToken).ConfigureAwait(false);
            return source.AsSpan().SequenceEqual(copy) ? null : $"{file.Copy} differs from its source {file.Source}.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"{file.Copy} could not be compared with its source: {exception.Message}";
        }
    }

    /// <summary>Replaces a link by a copy of the source, and tells whether it now matches.</summary>
    private static async Task<bool> CopyAgainAsync(SampledFile file, CancellationToken cancellationToken)
    {
        try
        {
            File.Delete(file.Copy);
            var source = new FileStream(file.Source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (source.ConfigureAwait(false))
            {
                var copy = OwnerOnlyFiles.CreateNew(file.Copy, readOnly: !OwnerOnlyFiles.IsWritableByOwner(file.Source));
                await using (copy.ConfigureAwait(false))
                {
                    await source.CopyToAsync(copy, cancellationToken).ConfigureAwait(false);
                    copy.Flush(flushToDisk: true);
                }
            }

            File.SetLastWriteTimeUtc(file.Copy, file.LastWriteUtc);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The difference found before is reported, and fails the check.
            return false;
        }

        return await DiffersAsync(file, cancellationToken).ConfigureAwait(false) is null;
    }

    private static async Task<byte[]> HashAsync(string path, CancellationToken cancellationToken)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (stream.ConfigureAwait(false))
        {
            return await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        }
    }
}
