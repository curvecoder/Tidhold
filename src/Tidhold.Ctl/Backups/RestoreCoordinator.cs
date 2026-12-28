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

        // Not interrupted: a stop given up half-way would leave the server down.
        if (await service.RunAsync(ServiceAction.Stop, CancellationToken.None).ConfigureAwait(false) is { } notStopped)
        {
            // Ctrl+C also reaches systemctl, while the service manager goes on with the stop: the server is started again.
            await output.WriteLineAsync($"The server could not be stopped ({notStopped}). Nothing was changed.").ConfigureAwait(false);
            return await StartAsync(CancellationToken.None).ConfigureAwait(false)
                ? await FailAsync("The server is running.").ConfigureAwait(false)
                : await FailAsync("The server does not answer: read its journal (journalctl -u tidhold).").ConfigureAwait(false);
        }

        string[] arguments = force ? ["restore-files", name, "--force"] : ["restore-files", name];
        bool restored;
        bool running;
        try
        {
            // Not interrupted either: the server would start on a mix of the files it had and the restored ones.
            restored = await runner.RunAsync(arguments, CancellationToken.None).ConfigureAwait(false) == 0;
        }
        finally
        {
            // The server starts again whatever happened.
            running = await StartAsync(CancellationToken.None).ConfigureAwait(false);
        }

        if (!restored)
        {
            var state = running ? "The server was started again." : "The server does not answer: read its journal (journalctl -u tidhold).";
            return await FailAsync($"The restore of {name} failed: the lines above say why. {state}").ConfigureAwait(false);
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
