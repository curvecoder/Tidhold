namespace Tidhold.Ctl.Backups;

/// <summary>
/// The part of a restore that root runs (ADR 0050): it refuses a copy that failed its check before anything stops, stops
/// the server, has <see cref="BackupRestorer"/> put the copy back as the service account, then starts the server and checks
/// /health/ready as an update does. The server is started again even when the restore failed.
/// </summary>
internal sealed class RestoreCoordinator(
    ReleaseLayout layout,
    BackupCatalog catalog,
    IServiceControl service,
    IServerProbe probe,
    IServiceAccountRunner runner,
    TextWriter output)
{
    public async Task<bool> RestoreAsync(string name, bool force, CancellationToken cancellationToken)
    {
        using var held = layout.TryLock();
        if (held is null)
        {
            return await FailAsync("Another tidholdctl operation is running. Nothing was changed.").ConfigureAwait(false);
        }

        if (catalog.Find(name) is not { } copy)
        {
            return await FailAsync($"There is no copy named {name}. Run tidholdctl backup --list to see the copies.").ConfigureAwait(false);
        }

        if (!copy.Passed && !force)
        {
            return await FailAsync($"The copy {name} did not pass its check, or has no manifest. Nothing was changed. Run tidholdctl backup --list to see why, and give --force to restore it anyway.").ConfigureAwait(false);
        }

        if (await service.RunAsync(ServiceAction.Stop, cancellationToken).ConfigureAwait(false) is { } notStopped)
        {
            return await FailAsync($"The server could not be stopped ({notStopped}). Nothing was changed.").ConfigureAwait(false);
        }

        string[] arguments = force ? ["restore-files", name, "--force"] : ["restore-files", name];
        var restored = await runner.RunAsync(arguments, cancellationToken).ConfigureAwait(false) == 0;
        var running = await StartAsync(cancellationToken).ConfigureAwait(false);
        if (!restored)
        {
            return await FailAsync($"The restore of {name} failed: the lines above say why. The server was started again.").ConfigureAwait(false);
        }

        if (!running)
        {
            return await FailAsync("The server does not answer after the restore: read its journal (journalctl -u tidhold).").ConfigureAwait(false);
        }

        await output.WriteLineAsync($"Copy {name} restored. The server is running.").ConfigureAwait(false);
        return true;
    }

    private async Task<bool> StartAsync(CancellationToken cancellationToken)
    {
        if (await service.RunAsync(ServiceAction.Start, cancellationToken).ConfigureAwait(false) is { } failed)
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
