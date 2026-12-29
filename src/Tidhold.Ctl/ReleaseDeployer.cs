using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>Updates to a new release and rolls back to the previous one, checking the server each time (ADR 0012).</summary>
internal sealed class ReleaseDeployer(
    ReleaseLayout layout,
    ReleaseExtractor extractor,
    IServiceControl service,
    IServerProbe probe,
    DatabaseRestorer restorer,
    UpdateFailureRecorder failures,
    TextWriter output,
    IOptions<ReleasesOptions> options)
{
    public async Task<bool> UpdateAsync(string archive, CancellationToken cancellationToken, bool allowDowngrade = false)
    {
        using var held = layout.TryLock();
        if (held is null)
        {
            return await FailAsync("Another tidholdctl operation is running. Nothing was changed.").ConfigureAwait(false);
        }

        var extracted = await ExtractCheckedAsync(archive, allowDowngrade, cancellationToken).ConfigureAwait(false);
        if (extracted.Version is not { } version)
        {
            return await FailAsync($"{extracted.Problem} Nothing was changed.").ConfigureAwait(false);
        }

        return await SwitchToAsync(version).ConfigureAwait(false);
    }

    // Not interrupted: a release given up on before its checks would stay in use although nobody knows whether it works.
    private async Task<bool> SwitchToAsync(ReleaseVersion version)
    {
        var (current, previous) = (layout.Current, layout.Previous);
        layout.Point(version, current);
        await output.WriteLineAsync($"Release {version} is installed. Restarting the server on it.").ConfigureAwait(false);
        if (await SwitchAsync(ServiceAction.Restart, CancellationToken.None).ConfigureAwait(false))
        {
            await output.WriteLineAsync($"Release {version} is running.").ConfigureAwait(false);
            return true;
        }

        if (current is null)
        {
            // Nothing to return to: remove the release so that running the installation again tries it afresh.
            layout.Forget(version);
            return await FailAsync($"Release {version} does not work and no release was active before it. It was removed so the installation can be run again. Read the server's journal (journalctl -u tidhold).").ConfigureAwait(false);
        }

        layout.Point(current, previous);
        await output.WriteLineAsync($"Release {version} does not work. Returning to {current}.").ConfigureAwait(false);
        await failures.RecordAsync(version, current, CancellationToken.None).ConfigureAwait(false);
        var restored = await SwitchAsync(ServiceAction.Restart, CancellationToken.None).ConfigureAwait(false);
        return await FailAsync(restored
            ? $"Release {current} is running again. Release {version} stays in {layout.FolderOf(version)} for inspection. If it migrated the database, {current} runs on the migrated schema (ADR 0004). The backup written before the migration is in {options.Value.BackupDirectory}."
            : $"Release {current} does not answer either: read the server's journal (journalctl -u tidhold).").ConfigureAwait(false);
    }

    // Checks then extracts a private copy of the download (ADR 0017): signature, then checksum, then the archive.
    private async Task<ExtractedRelease> ExtractCheckedAsync(string archive, bool allowDowngrade, CancellationToken cancellationToken)
    {
        if (!File.Exists(archive))
        {
            return ExtractedRelease.Failed($"The archive {archive} does not exist.");
        }

        ReleaseDownload download;
        try
        {
            download = await ReleaseDownload.CopyAsync(archive, layout, options.Value.MaximumArchiveSize, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return ExtractedRelease.Failed(exception.Message);
        }

        using (download)
        {
            if (await ReleaseSignature.FindProblemAsync(download.Archive, options.Value.SigningKeyFile, cancellationToken).ConfigureAwait(false) is { } untrusted)
            {
                return ExtractedRelease.Failed(untrusted);
            }

            if (await ReleaseChecksum.FindProblemAsync(download.Archive, cancellationToken).ConfigureAwait(false) is { } damaged)
            {
                return ExtractedRelease.Failed(damaged);
            }

            return await extractor.ExtractAsync(download.Archive, allowDowngrade, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<bool> RollbackAsync(bool restoreDatabase, CancellationToken cancellationToken)
    {
        using var held = layout.TryLock();
        if (held is null)
        {
            return await FailAsync("Another tidholdctl operation is running. Nothing was changed.").ConfigureAwait(false);
        }

        if (layout.IsRestoreUnfinished)
        {
            return await FailAsync($"{layout.UnfinishedRestore} Nothing was changed.").ConfigureAwait(false);
        }

        if (layout.Current is not { } current || layout.Previous is not { } previous || !layout.IsInstalled(previous))
        {
            return await FailAsync("There is no previous release to return to. Nothing was changed.").ConfigureAwait(false);
        }

        if (!restoreDatabase)
        {
            layout.Point(previous, current);
            await output.WriteLineAsync($"Returning from {current} to {previous}.").ConfigureAwait(false);
            return await ReportSwitchAsync(previous, ServiceAction.Restart, CancellationToken.None).ConfigureAwait(false);
        }

        if (restorer.FindBackupSince(layout.CurrentSinceUtc ?? DateTime.MaxValue) is not { } backup)
        {
            return await FailAsync($"Release {current} wrote no database backup, so it changed no schema: run rollback without --restore-database.").ConfigureAwait(false);
        }

        if (restorer.FindLinkProblem(backup) is { } link)
        {
            return await FailAsync(link + " Nothing was changed.").ConfigureAwait(false);
        }

        // Not interrupted from here on: a rollback given up half-way would leave the server down. Ctrl+C also reaches systemctl,
        // while the service manager goes on with the stop, so a stop reported as failed is followed by a start too.
        if (await service.RunAsync(ServiceAction.Stop, CancellationToken.None).ConfigureAwait(false) is { } notStopped)
        {
            await output.WriteLineAsync($"The server could not be stopped ({notStopped}). Nothing was changed.").ConfigureAwait(false);
            await ReportSwitchAsync(current, ServiceAction.Start, CancellationToken.None).ConfigureAwait(false);
            return false;
        }

        // Checked again once the server is stopped: until then it could still plant a link, as its last act.
        if (restorer.FindLinkProblem(backup) is { } planted)
        {
            await output.WriteLineAsync(planted + " Nothing was changed.").ConfigureAwait(false);
            await ReportSwitchAsync(current, ServiceAction.Start, CancellationToken.None).ConfigureAwait(false);
            return false;
        }

        return await RestoreAndSwitchAsync(backup, current, previous, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task<bool> RestoreAndSwitchAsync(string backup, ReleaseVersion current, ReleaseVersion previous, CancellationToken cancellationToken)
    {
        string aside;
        try
        {
            aside = restorer.Restore(backup);
        }
        catch (DatabaseNotPutBackException exception)
        {
            return await FailAsync($"The database could not be restored: {exception.Message} The server stays stopped.").ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The server is stopped: start the current release again rather than leave the service down.
            await output.WriteLineAsync($"The database could not be restored: {exception.Message} A copy made before the attempt, if there is one, is beside {options.Value.DatabaseFile}, named *.replaced-*.").ConfigureAwait(false);
            await ReportSwitchAsync(current, ServiceAction.Start, cancellationToken).ConfigureAwait(false);
            return false;
        }

        layout.Point(previous, current);
        await output.WriteLineAsync($"The database is back to {Path.GetFileName(backup)}. The one it replaced is kept as {aside}. Returning from {current} to {previous}.").ConfigureAwait(false);
        return await ReportSwitchAsync(previous, ServiceAction.Start, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> PruneAsync(CancellationToken cancellationToken)
    {
        using var held = layout.TryLock();
        if (held is null)
        {
            return await FailAsync("Another tidholdctl operation is running. Nothing was changed.").ConfigureAwait(false);
        }

        var kept = new[] { layout.Current, layout.Previous }.OfType<ReleaseVersion>().ToHashSet();
        var removable = layout.Installed().Where(version => !kept.Contains(version)).Skip(options.Value.ReleasesToKeep);
        foreach (var version in removable)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Delete(layout.FolderOf(version), recursive: true);
            await output.WriteLineAsync($"Removed release {version}.").ConfigureAwait(false);
        }

        return true;
    }

    public async Task StatusAsync(CancellationToken cancellationToken)
    {
        await output.WriteLineAsync($"Current release: {layout.Current?.Value ?? "none"}").ConfigureAwait(false);
        await output.WriteLineAsync($"Previous release: {layout.Previous?.Value ?? "none"}").ConfigureAwait(false);
        await output.WriteLineAsync($"Installed: {string.Join(", ", layout.Installed().Select(version => version.Value))}").ConfigureAwait(false);
        var ready = await probe.IsReadyAsync(cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync($"Server ready: {(ready ? "yes" : "no")}").ConfigureAwait(false);
        if (layout.IsRestoreUnfinished)
        {
            await output.WriteLineAsync($"Restore: unfinished. {layout.UnfinishedRestore}").ConfigureAwait(false);
        }
    }

    private async Task<bool> ReportSwitchAsync(ReleaseVersion version, ServiceAction action, CancellationToken cancellationToken)
    {
        if (await SwitchAsync(action, cancellationToken).ConfigureAwait(false))
        {
            await output.WriteLineAsync($"Release {version} is running.").ConfigureAwait(false);
            return true;
        }

        return await FailAsync($"Release {version} does not answer: read the server's journal (journalctl -u tidhold).").ConfigureAwait(false);
    }

    /// <summary>Starts or restarts the server, then checks it. Writes each failure.</summary>
    private async Task<bool> SwitchAsync(ServiceAction action, CancellationToken cancellationToken)
    {
        if (await service.RunAsync(action, cancellationToken).ConfigureAwait(false) is { } failed)
        {
            await output.WriteLineAsync($"The service manager failed: {failed}").ConfigureAwait(false);
            return false;
        }

        var problems = await probe.CheckAsync(cancellationToken).ConfigureAwait(false);
        foreach (var problem in problems)
        {
            await output.WriteLineAsync($"Check failed: {problem}").ConfigureAwait(false);
        }

        return problems.Count == 0;
    }

    private async Task<bool> FailAsync(string message)
    {
        await output.WriteLineAsync(message).ConfigureAwait(false);
        return false;
    }
}
