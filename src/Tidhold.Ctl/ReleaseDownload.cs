namespace Tidhold.Ctl;

/// <summary>
/// A private copy of the downloaded archive, its checksums and their signature, made before any check. The update
/// checks and extracts this copy only, so a file replaced in the download folder after the checks, by another account
/// that can write there, never reaches the installation.
/// </summary>
internal sealed class ReleaseDownload : IDisposable
{
    // SHA256SUMS.txt lists a few archives and its signature is under 100 bytes: a larger file is not one of them.
    private const long MaximumSideFileSize = 64 * 1024;

    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly DirectoryInfo folder;

    private ReleaseDownload(DirectoryInfo folder, string archive)
    {
        this.folder = folder;
        Archive = archive;
    }

    /// <summary>The copied archive; the checksum and signature files sit beside it.</summary>
    public string Archive { get; }

    /// <summary>Copies the archive and the files beside it that the checks read into a folder only root can open.</summary>
    /// <remarks>A missing archive or side file is left out; the checks then report it by its name.</remarks>
    public static async Task<ReleaseDownload> CopyAsync(string archive, ReleaseLayout layout, long maximumArchiveSize, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(layout.ReleasesDirectory);
        var path = Path.Combine(layout.ReleasesDirectory, $".download-{Guid.NewGuid():N}");
        var created = OperatingSystem.IsWindows() ? Directory.CreateDirectory(path) : Directory.CreateDirectory(path, OwnerOnly);
        var source = Path.GetDirectoryName(Path.GetFullPath(archive)) ?? ".";
        var copy = new ReleaseDownload(created, Path.Combine(created.FullName, Path.GetFileName(archive)));
        try
        {
            await CopyFileAsync(Path.GetFullPath(archive), Path.Combine(created.FullName, Path.GetFileName(archive)), maximumArchiveSize, cancellationToken).ConfigureAwait(false);
            foreach (var name in new[] { ReleaseChecksum.SumsFile, ReleaseSignature.SignatureFile })
            {
                await CopyFileAsync(Path.Combine(source, name), Path.Combine(created.FullName, name), MaximumSideFileSize, cancellationToken).ConfigureAwait(false);
            }

            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (folder.Exists)
        {
            folder.Delete(recursive: true);
        }
    }

    // Root copies what another account may have placed in the download folder: a link to /dev/zero or a pipe would
    // fill the disk or block every later update, so only plain files within the limit are copied.
    private static async Task CopyFileAsync(string from, string to, long maximumSize, CancellationToken cancellationToken)
    {
        var file = new FileInfo(from);
        if (!file.Exists && file.LinkTarget is null)
        {
            return;
        }

        if (file.LinkTarget is not null || (file.Attributes & (FileAttributes.Device | FileAttributes.ReparsePoint)) != default)
        {
            throw new InvalidDataException($"{from} is not a regular file: download it again into a folder only root can write.");
        }

        if (file.Length > maximumSize)
        {
            throw new InvalidDataException($"{from} is larger than {maximumSize} bytes ({ReleasesOptions.SectionName}:MaximumArchiveSize for archives).");
        }

        var reader = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 81920, useAsync: true);
        await using (reader.ConfigureAwait(false))
        {
            var writer = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 81920, useAsync: true);
            await using (writer.ConfigureAwait(false))
            {
                // The length was checked before opening; reading one byte more than the limit proves it did not grow since.
                var buffer = new byte[81920];
                long copied = 0;
                int read;
                while ((read = await reader.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    copied += read;
                    if (copied > maximumSize)
                    {
                        throw new InvalidDataException($"{from} grew past {maximumSize} bytes while it was copied.");
                    }

                    await writer.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }
}
