using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Unicode;

namespace Tidhold.Ctl;

/// <summary>
/// Extracts a release archive into releases/&lt;version&gt;/. The version comes from the archive's release.json, never
/// from its name. Only files and folders are accepted, without setuid or setgid, readable and writable by their owner and
/// writable by no one else: the packaging writes nothing else, a link entry, even one TarFile accepts, could chain with
/// another to reach outside the release folder, and a file the service account could write would let it change the code
/// root starts.
/// </summary>
internal sealed class ReleaseExtractor(ReleaseLayout layout)
{
    public async Task<ExtractedRelease> ExtractAsync(string archive, bool allowDowngrade, CancellationToken cancellationToken)
    {
        var staging = Directory.CreateDirectory(Path.Combine(layout.ReleasesDirectory, $".incoming-{Guid.NewGuid():N}"));
        try
        {
            if (await FindForbiddenEntryAsync(archive, cancellationToken).ConfigureAwait(false) is { } forbidden)
            {
                return ExtractedRelease.Failed($"The archive entry {forbidden} is not a plain file or folder that root alone can write.");
            }

            await UnpackAsync(archive, staging.FullName, cancellationToken).ConfigureAwait(false);
            var version = await ReadVersionAsync(Path.Combine(staging.FullName, ReleaseLayout.ManifestFile), cancellationToken).ConfigureAwait(false);
            if (version is null)
            {
                return ExtractedRelease.Failed($"The archive has no {ReleaseLayout.ManifestFile} with a valid version.");
            }

            if (version == layout.Current)
            {
                return ExtractedRelease.Failed($"Release {version} is already running.");
            }

            if (version == layout.Previous)
            {
                return ExtractedRelease.Failed($"Release {version} is already installed: use rollback to return to it.");
            }

            // A pruned release would otherwise install again with the flaws its successors fixed (ADR 0017).
            if (!allowDowngrade && layout.Current is { } running && version.IsOlderThan(running))
            {
                return ExtractedRelease.Failed($"Release {version} is older than the running release {running}: use rollback, or update with --allow-downgrade.");
            }

            // Left by an update whose checks failed, or kept by prune: neither runs, and the archive was just checked
            // against the release key, so the new copy replaces it and the update can be tried again.
            if (Directory.Exists(layout.FolderOf(version)))
            {
                Directory.Delete(layout.FolderOf(version), recursive: true);
            }

            Directory.Move(staging.FullName, layout.FolderOf(version));
            layout.MarkInstalled(version);
            return ExtractedRelease.Succeeded(version);
        }
        // TarReader reports a malformed header with any of FormatException, OverflowException (a size field out of range,
        // found by AFL++) or NotSupportedException (an entry type it cannot read): all three mean a damaged archive.
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException
            or FormatException or OverflowException or NotSupportedException)
        {
            return ExtractedRelease.Failed($"The archive could not be extracted: {exception.Message}");
        }
        finally
        {
            if (staging.Exists)
            {
                staging.Delete(recursive: true);
            }
        }
    }

    private const UnixFileMode ForbiddenModes = UnixFileMode.SetUser | UnixFileMode.SetGroup | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;

    // What the packaging gives every entry. A folder its owner cannot open or write would also stop the removal of a
    // failed extraction when the tool does not run as root.
    private static UnixFileMode OwnerModes(TarEntryType type) => type == TarEntryType.Directory
        ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        : UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private static async Task<string?> FindForbiddenEntryAsync(string archive, CancellationToken cancellationToken)
    {
        var file = File.OpenRead(archive);
        await using (file.ConfigureAwait(false))
        {
            var gzip = new GZipStream(file, CompressionMode.Decompress);
            await using (gzip.ConfigureAwait(false))
            {
                var reader = new TarReader(gzip);
                await using (reader.ConfigureAwait(false))
                {
                    while (await reader.GetNextEntryAsync(cancellationToken: cancellationToken).ConfigureAwait(false) is { } entry)
                    {
                        if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.Directory)
                            || (entry.Mode & ForbiddenModes) != UnixFileMode.None
                            || (entry.Mode & OwnerModes(entry.EntryType)) != OwnerModes(entry.EntryType))
                        {
                            return entry.Name;
                        }
                    }
                }
            }
        }

        return null;
    }

    private static async Task UnpackAsync(string archive, string destination, CancellationToken cancellationToken)
    {
        var file = File.OpenRead(archive);
        await using (file.ConfigureAwait(false))
        {
            var gzip = new GZipStream(file, CompressionMode.Decompress);
            await using (gzip.ConfigureAwait(false))
            {
                // TarFile also refuses entries whose name resolves outside the destination.
                await TarFile.ExtractToDirectoryAsync(gzip, destination, overwriteFiles: false, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static async Task<ReleaseVersion?> ReadVersionAsync(string manifest, CancellationToken cancellationToken)
    {
        if (!File.Exists(manifest))
        {
            return null;
        }

        // The JSON reader checks the structure but leaves string bytes to GetString, which throws on invalid UTF-8.
        var bytes = await File.ReadAllBytesAsync(manifest, cancellationToken).ConfigureAwait(false);
        if (!Utf8.IsValid(bytes))
        {
            return null;
        }

        using var document = JsonDocument.Parse(bytes);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("version", out var version)
            && version.ValueKind == JsonValueKind.String
            ? ReleaseVersion.TryParse(version.GetString())
            : null;
    }
}

/// <summary>The outcome of an extraction: the installed version, or the reason it failed.</summary>
internal sealed record ExtractedRelease(ReleaseVersion? Version, string? Problem)
{
    public static ExtractedRelease Succeeded(ReleaseVersion version) => new(version, null);

    public static ExtractedRelease Failed(string problem) => new(null, problem);
}
