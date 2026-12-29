namespace Tidhold.Ctl.Backups;

/// <summary>
/// The part of a restore that root runs (ADR 0050): it refuses a copy that failed its check before anything stops, stops
/// the server, has <see cref="BackupRestorer"/> put the copy back as the service account, then starts the server and checks
/// /health/ready as an update does. The server is started again when the restore failed before it changed anything. Stopped
/// half-way, it leaves files missing, which the programs that synchronise would take for deleted: the server stays stopped.
/// </summary>
internal sealed class RestoreCoordinator(
    ReleaseLayout layout,
    BackupCatalog catalog,
    IServiceControl service,
    IServerProbe probe,
    IServiceAccountRunner runner,
    TextWriter output)
{
    /// <summary>What <c>restore-files</c> returns when it stopped after it began to put the copy back.</summary>
    public const int HalfWayExitCode = 3;

    // Done, refused, or called with the wrong options: in each case the files are those of one moment.
    private static readonly int[] WholeExitCodes = [0, 1, 2];

    public async Task<bool> RestoreAsync(string name, bool force, CancellationToken cancellationToken)
    {
        using var held = layout.TryLock();
        if (held is null)
        {
            return await FailAsync("Another tidholdctl operation is running. Nothing was changed.").ConfigureAwait(false);
        }

        if (WhyNotRestorable(name, force) is { } reason)
        {
            return await FailAsync(reason).ConfigureAwait(false);
        }

        // Noted before anything changes, so that a power cut in the middle is known too.
        var wasUnfinished = layout.IsRestoreUnfinished;
        layout.NoteRestore(isUnfinished: true);

        // Not interrupted: a stop given up half-way would leave the server down.
        if (await service.RunAsync(ServiceAction.Stop, CancellationToken.None).ConfigureAwait(false) is { } notStopped)
        {
            return await FailToStopAsync(notStopped, wasUnfinished).ConfigureAwait(false);
        }

        string[] arguments = force ? ["restore-files", name, "--force"] : ["restore-files", name];
        // Not interrupted either: the server would start on a mix of the files it had and the restored ones. Should this throw,
        // nobody knows how far it went: the server stays stopped.
        var code = await runner.RunAsync(arguments, CancellationToken.None).ConfigureAwait(false);
        var running = false;
        if (code == 0 || (!wasUnfinished && WholeExitCodes.Contains(code)))
        {
            layout.NoteRestore(isUnfinished: false);
            running = await StartAsync(CancellationToken.None).ConfigureAwait(false);
        }

        if (code == 0 && running)
        {
            await output.WriteLineAsync($"Copy {name} restored. The server is running.").ConfigureAwait(false);
            return true;
        }

        return await FailAsync(code switch
        {
            0 => "The server does not answer after the restore: read its journal (journalctl -u tidhold).",
            _ when !WholeExitCodes.Contains(code) => $"The restore of {name} stopped half-way: the lines above say why. The server stays stopped. Correct the cause first. {layout.UnfinishedRestore}",
            _ when wasUnfinished => $"The restore of {name} failed: the lines above say why. The server stays stopped. {layout.UnfinishedRestore}",
            _ when running => $"The restore of {name} failed: the lines above say why. The server was started again.",
            _ => $"The restore of {name} failed: the lines above say why. The server does not answer: read its journal (journalctl -u tidhold).",
        }).ConfigureAwait(false);
    }

    private async Task<bool> FailToStopAsync(string problem, bool wasUnfinished)
    {
        await output.WriteLineAsync($"The server could not be stopped ({problem}). Nothing was changed.").ConfigureAwait(false);
        if (wasUnfinished)
        {
            return await FailAsync(layout.UnfinishedRestore).ConfigureAwait(false);
        }

        // Ctrl+C also reaches systemctl, while the service manager goes on with the stop: the server is started again.
        layout.NoteRestore(isUnfinished: false);
        return await StartAsync(CancellationToken.None).ConfigureAwait(false)
            ? await FailAsync("The server is running.").ConfigureAwait(false)
            : await FailAsync("The server does not answer: read its journal (journalctl -u tidhold).").ConfigureAwait(false);
    }

    private string? WhyNotRestorable(string name, bool force) => catalog.Find(name) switch
    {
        null => $"There is no copy named {name}. Run tidholdctl backup --list to see the copies.",
        { Passed: false } when !force => $"The copy {name} did not pass its check, or has no manifest. Nothing was changed. Run tidholdctl backup --list to see why, and give --force to restore it anyway.",
        _ => null,
    };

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
