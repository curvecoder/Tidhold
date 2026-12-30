using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Makes a copy of the database, the files of every storage location, the Data Protection keys and the settings, checks
/// it, then removes the oldest copies (ADR 0050). It runs as the service account: under the systemd timer, or started by
/// root through <see cref="IServiceAccountRunner"/>. The outcome is left for the server in <see cref="BackupStatus"/>.
/// </summary>
internal sealed class BackupWriter(
    IOptions<BackupsOptions> backups,
    IOptions<ReleasesOptions> releases,
    BackupCatalog catalog,
    ReleaseLayout layout,
    TreeCopier copier,
    BackupStatusRecorder status,
    TextWriter output,
    TimeProvider clock)
{
    public async Task<bool> WriteAsync(CancellationToken cancellationToken)
    {
        var destination = backups.Value.Destination;
        if (destination.Length == 0)
        {
            return await FailAsync(destination, $"No destination is set: set {BackupsOptions.SectionName}:Destination in /etc/tidhold/tidholdctl.json, then run tidholdctl backup --enable.", cancellationToken).ConfigureAwait(false);
        }

        if (layout.IsRestoreUnfinished)
        {
            // The files are half those of a copy: this one would pass its check and push a good copy out.
            return await FailAsync(destination, $"{layout.UnfinishedRestore} Nothing is copied meanwhile.", cancellationToken).ConfigureAwait(false);
        }

        if (!Directory.Exists(destination))
        {
            return await FailAsync(destination, $"The destination {destination} does not exist. Is its disk mounted?", cancellationToken).ConfigureAwait(false);
        }

        if (FindOverlap(destination, [DataFolder, backups.Value.KeysDirectory, .. backups.Value.SettingsPaths]) is { } overlap)
        {
            return await FailAsync(destination, overlap, cancellationToken).ConfigureAwait(false);
        }

        using var held = DestinationLock.Take(destination);
        if (held.Unwritable is { } unwritable)
        {
            return await FailAsync(destination, unwritable, cancellationToken).ConfigureAwait(false);
        }

        if (!held.Held)
        {
            // Not a failure of the backup: the other run is making or using a copy right now.
            await output.WriteLineAsync($"{held.Busy} Nothing was copied.").ConfigureAwait(false);
            return false;
        }

        catalog.RemovePartials();
        return await WriteCopyAsync(destination, cancellationToken).ConfigureAwait(false);
    }

    private string DataFolder => Path.GetDirectoryName(releases.Value.DatabaseFile) ?? releases.Value.DatabaseFile;

    private async Task<bool> WriteCopyAsync(string destination, CancellationToken cancellationToken)
    {
        var startedAt = clock.GetUtcNow();
        var name = UniqueName(destination, startedAt);
        var partial = Path.Combine(destination, BackupLayout.PartialPrefix + name);
        var previous = catalog.NewestPassed();
        try
        {
            var (manifest, problem) = await FillAsync(partial, previous?.Path, startedAt, cancellationToken).ConfigureAwait(false);
            if (manifest is null)
            {
                Directory.Delete(partial, recursive: true);
                return await FailAsync(destination, problem ?? "The copy stopped.", cancellationToken).ConfigureAwait(false);
            }

            // Older copies are removed once this one passed: it must be on the disk by then, not only in memory.
            OwnerOnlyFiles.FlushDisks();
            Directory.Move(partial, Path.Combine(destination, name));
            return await FinishAsync(destination, name, previous?.Name, manifest, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SqliteException)
        {
            // A full or unplugged disk ends here. The half-written copy is removed so that it does not fill the disk.
            if (Directory.Exists(partial))
            {
                Directory.Delete(partial, recursive: true);
            }

            return await FailAsync(destination, $"The copy stopped: {exception.Message}", cancellationToken).ConfigureAwait(false);
        }
    }

    // Two backups started within the same second, by hand and by the timer, get two names.
    private static string UniqueName(string destination, DateTimeOffset time)
    {
        var stamp = BackupLayout.NameOf(time);
        var name = stamp;
        var suffix = 1;
        while (Directory.Exists(Path.Combine(destination, name)))
        {
            suffix++;
            name = string.Create(CultureInfo.InvariantCulture, $"{stamp}-{suffix}");
        }

        return name;
    }

    private async Task<(BackupManifest? Manifest, string? Problem)> FillAsync(string copy, string? previous, DateTimeOffset startedAt, CancellationToken cancellationToken)
    {
        var settings = backups.Value;
        var problems = new ProblemList();
        var sample = new FileSample(settings.CheckSampleSize);
        OwnerOnlyFiles.CreateDirectory(Path.Combine(copy, BackupLayout.DatabaseFolder));
        var database = Path.Combine(copy, BackupLayout.DatabaseFolder, Path.GetFileName(releases.Value.DatabaseFile));

        // The database first: the files copied after it may be newer, never older, than what it describes.
        BackupDatabase.Copy(releases.Value.DatabaseFile, database);
        var locations = BackupDatabase.ReadLocations(database);
        if (FindOverlap(settings.Destination, locations.Select(location => location.RootPath), locations) is { } overlap)
        {
            return (null, overlap);
        }

        var totals = BackupTotals.Empty;
        foreach (var location in locations)
        {
            if (!Directory.Exists(location.RootPath))
            {
                problems.Add($"The storage location {location.Name} ({location.RootPath}) cannot be reached: its files are not in this copy.");
                continue;
            }

            if (location.LacksItsDisk())
            {
                problems.Add($"The disk of the storage location {location.Name} ({location.RootPath}) is not mounted: {location.MarkerPath} is missing. Its files are not in this copy.");
                continue;
            }

            totals = totals.Add(await CopyAsync(location.RootPath, copy, previous, Path.Combine(BackupLayout.FilesFolder, location.Id), sample, problems, cancellationToken).ConfigureAwait(false));

            // A file gone during the copy is taken for a deleted one. When the whole disk went, all the rest looks deleted too.
            if (!Directory.Exists(location.RootPath) || location.LacksItsDisk())
            {
                problems.Add($"The disk of the storage location {location.Name} ({location.RootPath}) went away during the copy: files are missing from this copy.");
            }
        }

        if (!Directory.Exists(settings.KeysDirectory))
        {
            problems.Add($"The keys folder {settings.KeysDirectory} does not exist: sessions and second factors could not be read after a restore.");
        }

        totals = totals.Add(await CopyAsync(settings.KeysDirectory, copy, previous, BackupLayout.KeysFolder, sample, problems, cancellationToken).ConfigureAwait(false));
        foreach (var path in settings.SettingsPaths)
        {
            totals = totals.Add(await CopyAsync(path, copy, previous, Path.Combine(BackupLayout.SettingsFolder, BackupLayout.SettingsFolderOf(path)), sample, problems, cancellationToken).ConfigureAwait(false));
        }

        var check = await BackupChecker.CheckAsync(database, sample, problems, cancellationToken).ConfigureAwait(false);
        var manifest = new BackupManifest(
            BackupManifest.CurrentFormat, startedAt, clock.GetUtcNow(), releases.Value.DatabaseFile, settings.KeysDirectory, locations, settings.SettingsPaths, totals, check);
        await WriteManifestAsync(copy, manifest, cancellationToken).ConfigureAwait(false);
        return (manifest, null);
    }

    private Task<BackupTotals> CopyAsync(string source, string copy, string? previous, string folder, FileSample sample, ProblemList problems, CancellationToken cancellationToken) =>
        copier.CopyAsync(source, Path.Combine(copy, folder), previous is null ? null : Path.Combine(previous, folder), sample, problems, cancellationToken);

    private static async Task WriteManifestAsync(string copy, BackupManifest manifest, CancellationToken cancellationToken)
    {
        var stream = OwnerOnlyFiles.CreateNew(Path.Combine(copy, BackupManifest.FileName));
        await using (stream.ConfigureAwait(false))
        {
            await JsonSerializer.SerializeAsync(stream, manifest, BackupManifest.Json, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> FinishAsync(string destination, string name, string? previous, BackupManifest manifest, CancellationToken cancellationToken)
    {
        var totals = manifest.Totals;
        var passed = manifest.Check.Passed;
        var finishedAt = manifest.FinishedAt;
        await status.RecordAsync(
            new BackupStatus(
                finishedAt,
                passed ? BackupStatus.Succeeded : BackupStatus.CheckFailed,
                name,
                destination,
                totals.Bytes,
                totals.CopiedBytes,
                passed ? finishedAt : status.LastSuccessAt(),
                passed ? null : string.Join(" ", manifest.Check.Problems),
                manifest.Check.ProblemCount),
            cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"Copy {name} written to {destination}: {totals.Files} files, {ByteSizeFormatter.Format(totals.Bytes)}. {totals.CopiedFiles} files ({ByteSizeFormatter.Format(totals.CopiedBytes)}) copied, {totals.LinkedFiles} linked from {previous ?? "no previous copy"}.")).ConfigureAwait(false);
        if (totals.SkippedLinks > 0)
        {
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{totals.SkippedLinks} links found in the data were left out, never followed.")).ConfigureAwait(false);
        }

        if (manifest.Check.CopiedAgain > 0)
        {
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{manifest.Check.CopiedAgain} files damaged in the previous copy were copied again. The disk of {destination} may be failing: check it.")).ConfigureAwait(false);
        }

        if (!passed)
        {
            await output.WriteLineAsync($"The check FAILED. No older copy was removed. {string.Join(" ", manifest.Check.Problems)}").ConfigureAwait(false);
            return false;
        }

        await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"Check passed: database {manifest.Check.DatabaseIntegrity}, {manifest.Check.SampledFiles} files compared with their source.")).ConfigureAwait(false);
        foreach (var removed in catalog.Rotate(cancellationToken))
        {
            await output.WriteLineAsync($"Removed the old copy {removed}.").ConfigureAwait(false);
        }

        return true;
    }

    private async Task<bool> FailAsync(string destination, string problem, CancellationToken cancellationToken)
    {
        await output.WriteLineAsync($"The backup FAILED. {problem}").ConfigureAwait(false);
        await status.RecordAsync(
            new BackupStatus(clock.GetUtcNow(), BackupStatus.Failed, null, destination, 0, 0, status.LastSuccessAt(), problem, Problems: 1),
            cancellationToken).ConfigureAwait(false);
        return false;
    }

    // A destination inside the data would copy itself into each new copy, and a copy inside it could be removed with the data.
    private static string? FindOverlap(string destination, IEnumerable<string> folders, IReadOnlyList<BackupLocation>? locations = null)
    {
        var overlapping = folders.FirstOrDefault(folder => folder.Length > 0 && Path.IsPathFullyQualified(folder) && BackupLayout.Overlaps(destination, folder));
        if (overlapping is null)
        {
            return null;
        }

        var location = locations?.FirstOrDefault(entry => string.Equals(entry.RootPath, overlapping, StringComparison.Ordinal));
        var what = location is null ? overlapping : $"the storage location {location.Name} ({overlapping})";
        return $"The destination {destination} overlaps {what}. Choose a folder outside the data, preferably on another disk.";
    }
}
