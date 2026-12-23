using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Backups;

/// <summary>A copy in the destination folder, with its manifest, or null when it is missing or cannot be read.</summary>
internal sealed record BackupCopy(string Name, string Path, BackupManifest? Manifest)
{
    /// <summary>Whether the copy is complete and passed its check, the only copies a restore takes without --force.</summary>
    public bool Passed => Manifest?.Check.Passed == true;
}

/// <summary>The copies in the destination folder: listing, finding one by name and removing the oldest (ADR 0050).</summary>
internal sealed class BackupCatalog(IOptions<BackupsOptions> options, TextWriter output)
{
    /// <summary>The copies, newest first. Empty when the destination is not set or cannot be reached.</summary>
    public IReadOnlyList<BackupCopy> List()
    {
        var destination = options.Value.Destination;
        if (destination.Length == 0 || !Directory.Exists(destination))
        {
            return [];
        }

        return [.. Directory.EnumerateDirectories(destination)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Where(BackupLayout.IsCopyName)
            .OrderDescending(StringComparer.Ordinal)
            .Select(name => Read(Path.Combine(destination, name)))];
    }

    /// <summary>The copy of this name, or null when there is none or the name is not one of a copy.</summary>
    public BackupCopy? Find(string name)
    {
        var destination = options.Value.Destination;
        if (!BackupLayout.IsCopyName(name) || destination.Length == 0)
        {
            return null;
        }

        var folder = Path.Combine(destination, name);
        return Directory.Exists(folder) && new DirectoryInfo(folder).LinkTarget is null ? Read(folder) : null;
    }

    /// <summary>The newest copy that passed its check, which the next copy links its unchanged files to.</summary>
    public BackupCopy? NewestPassed() => List().FirstOrDefault(copy => copy.Passed);

    /// <summary>
    /// Keeps the <see cref="BackupsOptions.CopiesToKeep"/> newest copies that passed their check, removes the older ones,
    /// and removes every copy that failed its check and is older than the newest good one.
    /// </summary>
    /// <returns>The names of the removed copies.</returns>
    public IReadOnlyList<string> Rotate(CancellationToken cancellationToken)
    {
        var copies = List();
        var newestPassed = copies.FirstOrDefault(copy => copy.Passed)?.Name;
        if (newestPassed is null)
        {
            return [];
        }

        var removed = new List<string>();
        var kept = 0;
        foreach (var copy in copies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var keep = copy.Passed ? ++kept <= options.Value.CopiesToKeep : string.CompareOrdinal(copy.Name, newestPassed) > 0;
            if (!keep)
            {
                Directory.Delete(copy.Path, recursive: true);
                removed.Add(copy.Name);
            }
        }

        return removed;
    }

    /// <summary>Removes the folders of copies a stopped backup left half-written.</summary>
    public void RemovePartials()
    {
        foreach (var folder in Directory.EnumerateDirectories(options.Value.Destination, BackupLayout.PartialPrefix + "*"))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Writes one line per copy: name, date, size, new bytes and check.</summary>
    public async Task ListAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (settings.Destination.Length == 0)
        {
            await output.WriteLineAsync($"No destination is set: set {BackupsOptions.SectionName}:Destination in /etc/tidhold/tidholdctl.json.").ConfigureAwait(false);
            return;
        }

        var copies = List();
        if (copies.Count == 0)
        {
            await output.WriteLineAsync($"No copy in {settings.Destination}.").ConfigureAwait(false);
            return;
        }

        foreach (var copy in copies)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await output.WriteLineAsync(Describe(copy)).ConfigureAwait(false);
        }
    }

    internal static string Describe(BackupCopy copy)
    {
        if (copy.Manifest is not { } manifest)
        {
            return $"{copy.Name}  no manifest: unfinished or damaged, restored only with --force";
        }

        var check = manifest.Check.Passed ? "check passed" : $"check FAILED: {manifest.Check.Problems.FirstOrDefault()}";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{copy.Name}  {manifest.FinishedAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC  {ByteSizeFormatter.Format(manifest.Totals.Bytes)} ({ByteSizeFormatter.Format(manifest.Totals.CopiedBytes)} new)  {manifest.Totals.Files} files  {check}");
    }

    /// <summary>The manifest <paramref name="content"/> holds, or null when it lacks a part. Throws <see cref="JsonException"/> when it is not JSON.</summary>
    internal static BackupManifest? ManifestOf(byte[] content) =>
        JsonSerializer.Deserialize<BackupManifest>(content, BackupManifest.Json) is { } manifest && manifest.IsWellFormed() ? manifest : null;

    // The destination can be written by the service account, so its files are read with care: no link, no pipe, a bounded size.
    private static BackupCopy Read(string folder)
    {
        var name = Path.GetFileName(folder);
        try
        {
            var content = NoFollowFile.ReadRegular(Path.Combine(folder, BackupManifest.FileName), BackupManifest.MaximumBytes);
            return new BackupCopy(name, folder, content is null ? null : ManifestOf(content));
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // Listed as a copy without a readable manifest: a restore then needs --force, which the listing says.
            return new BackupCopy(name, folder, null);
        }
    }
}
