using System.IO.Compression;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Files;

/// <summary>Sends a folder and everything below it as one zip archive, written while it is sent.</summary>
internal sealed partial class FolderArchiveWriter(FileNameRules rules, IOptions<FilesOptions> files, ILogger<FolderArchiveWriter> logger)
{
    private static readonly DateTime OldestZipDate = new(1980, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime NewestZipDate = new(2107, 12, 31, 23, 59, 58, DateTimeKind.Utc);

    /// <summary>
    /// The archive of <paramref name="folder"/>, written straight to the response: nothing is kept in memory or on disk, so
    /// a folder of any size costs the same.
    /// </summary>
    public IResult Archive(DirectoryInfo folder, RelativePath path, string archiveName, CancellationToken cancellationToken)
    {
        var settings = files.Value;
        return TypedResults.Stream(
            output => WriteAsync(output, folder, path, settings, cancellationToken),
            "application/zip",
            fileDownloadName: $"{archiveName}.zip");
    }

    private async Task WriteAsync(Stream output, DirectoryInfo folder, RelativePath path, FilesOptions settings, CancellationToken cancellationToken)
    {
        var deferred = new DeferredWriteStream(output, settings.TransferBufferBytes);
        await using (deferred.ConfigureAwait(false))
        {
            await WriteEntriesAsync(deferred, folder, path, settings, cancellationToken).ConfigureAwait(false);
            await deferred.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WriteEntriesAsync(DeferredWriteStream output, DirectoryInfo folder, RelativePath path, FilesOptions settings, CancellationToken cancellationToken)
    {
        var archive = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken).ConfigureAwait(false);
        await using (archive.ConfigureAwait(false))
        {
            var pending = new Stack<(DirectoryInfo Folder, RelativePath Path, string Prefix)>();
            pending.Push((folder, path, string.Empty));
            while (pending.TryPop(out var current))
            {
                foreach (var entry in OpenableEntries(current.Folder, current.Path))
                {
                    var name = current.Prefix + entry.Info.Name;
                    if (entry.Info is DirectoryInfo subfolder)
                    {
                        archive.CreateEntry(name + "/");
                        pending.Push((subfolder, entry.Path, name + "/"));
                        continue;
                    }

                    await AddFileAsync(archive, (FileInfo)entry.Info, name, settings, cancellationToken).ConfigureAwait(false);
                    await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>
    /// The entries a user could open through Tidhold, in a stable order. Links are left out: one could lead outside the
    /// folder, and the archive must hold only what the listing shows.
    /// </summary>
    private IEnumerable<(FileSystemInfo Info, RelativePath Path)> OpenableEntries(DirectoryInfo folder, RelativePath path) =>
        folder.EnumerateFileSystemInfos()
            .Where(entry => entry.LinkTarget is null && !entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .Select(entry => (Info: entry, Path: path.Append(entry.Name, rules).Path))
            .Where(entry => string.Equals(entry.Path?.Name, entry.Info.Name, StringComparison.Ordinal))
            .OrderBy(entry => entry.Info.Name, StringComparer.Ordinal)
            .Select(entry => (entry.Info, entry.Path ?? path));

    private async Task AddFileAsync(ZipArchive archive, FileInfo file, string name, FilesOptions settings, CancellationToken cancellationToken)
    {
        FileStream source;
        try
        {
            source = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, settings.TransferBufferBytes, useAsync: true);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
        {
            // The archive is already on its way, so the response can no longer fail: a file deleted or locked since the
            // folder was read is left out, and the journal says which.
            LogFileLeftOut(logger, name, exception.GetType().Name);
            return;
        }

        await using (source.ConfigureAwait(false))
        {
            var entry = archive.CreateEntry(name, settings.ArchiveCompressionLevel);
            entry.LastWriteTime = ZipDateOf(file.LastWriteTimeUtc);
            var target = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using (target.ConfigureAwait(false))
            {
                await source.CopyToAsync(target, settings.TransferBufferBytes, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // A zip archive has no date outside these years. Files copied from an old camera or a FAT disk may say 1970.
    private static DateTimeOffset ZipDateOf(DateTime written) =>
        new(Math.Clamp(written.Ticks, OldestZipDate.Ticks, NewestZipDate.Ticks), TimeSpan.Zero);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A file was left out of a folder archive: {Name} ({Reason}).")]
    private static partial void LogFileLeftOut(ILogger logger, string name, string reason);
}
