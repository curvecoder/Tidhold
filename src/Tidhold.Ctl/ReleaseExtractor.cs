using System.Formats.Tar;
using System.IO.Compression;
using System.Text.Json;

namespace Tidhold.Ctl;

/// <summary>
/// Extracts a release archive into releases/&lt;version&gt;/. The version comes from the archive's release.json, never
/// from its name. Only files and folders are accepted, without setuid or setgid: the packaging writes nothing else, and
/// a link entry, even one TarFile accepts, could chain with another to reach outside the release folder.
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
                return ExtractedRelease.Failed($"The archive entry {forbidden} is not a plain file or folder.");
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
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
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
                            || (entry.Mode & (UnixFileMode.SetUser | UnixFileMode.SetGroup)) != UnixFileMode.None)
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

        var stream = File.OpenRead(manifest);
        await using (stream.ConfigureAwait(false))
        {
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("version", out var version)
                && version.ValueKind == JsonValueKind.String
                ? ReleaseVersion.TryParse(version.GetString())
                : null;
        }
    }
}

/// <summary>The outcome of an extraction: the installed version, or the reason it failed.</summary>
internal sealed record ExtractedRelease(ReleaseVersion? Version, string? Problem)
{
    public static ExtractedRelease Succeeded(ReleaseVersion version) => new(version, null);

    public static ExtractedRelease Failed(string problem) => new(null, problem);
}
