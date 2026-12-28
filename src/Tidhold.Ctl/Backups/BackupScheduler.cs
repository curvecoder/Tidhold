using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Turns the backup timer on and off (ADR 0050). The timer and its service ship disabled. Enabling writes two drop-in
/// files: the schedule of the settings, and the destination as the only folder outside the data the service may write.
/// </summary>
internal sealed class BackupScheduler(IOptions<BackupsOptions> options, ICommandRunner commands, TextWriter output)
{
    public const string TimerUnit = "tidhold-backup.timer";
    public const string ServiceUnit = "tidhold-backup.service";

    public async Task<bool> EnableAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (settings.Destination.Length == 0)
        {
            return await FailAsync($"No destination is set: set {BackupsOptions.SectionName}:Destination in /etc/tidhold/tidholdctl.json first.").ConfigureAwait(false);
        }

        if (!Directory.Exists(settings.Destination))
        {
            return await FailAsync($"The destination {settings.Destination} does not exist. Mount its disk, then create it for the service account: install -d -m 700 -o tidhold -g tidhold {settings.Destination}").ConfigureAwait(false);
        }

        await WriteDropInAsync(TimerUnit, "schedule.conf", $"[Timer]\nOnCalendar=\nOnCalendar={settings.Schedule}\n", cancellationToken).ConfigureAwait(false);
        // With the dash, systemd starts the backup even when the folder is missing: the backup then reports the unplugged disk,
        // where systemd would refuse to start it and nobody would be told.
        await WriteDropInAsync(ServiceUnit, "destination.conf", $"[Service]\nReadWritePaths=-{settings.Destination}\n", cancellationToken).ConfigureAwait(false);
        if (!await RunAsync([settings.SystemctlPath, "daemon-reload"], cancellationToken).ConfigureAwait(false)
            || !await RunAsync([settings.SystemctlPath, "enable", "--now", TimerUnit], cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await output.WriteLineAsync($"Backups to {settings.Destination} run on the schedule {settings.Schedule}. See the next run with: systemctl list-timers {TimerUnit}").ConfigureAwait(false);
        return true;
    }

    public async Task<bool> DisableAsync(CancellationToken cancellationToken)
    {
        if (!await RunAsync([options.Value.SystemctlPath, "disable", "--now", TimerUnit], cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await output.WriteLineAsync("Scheduled backups are off. The copies already made are kept.").ConfigureAwait(false);
        return true;
    }

    private Task WriteDropInAsync(string unit, string file, string content, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(options.Value.SystemdDirectory, unit + ".d");
        Directory.CreateDirectory(folder);
        return File.WriteAllTextAsync(Path.Combine(folder, file), content, cancellationToken);
    }

    private async Task<bool> RunAsync(string[] command, CancellationToken cancellationToken)
    {
        if (await commands.RunAsync(command, cancellationToken).ConfigureAwait(false) is not { } failure)
        {
            return true;
        }

        return await FailAsync($"The service manager failed: {failure}").ConfigureAwait(false);
    }

    private async Task<bool> FailAsync(string message)
    {
        await output.WriteLineAsync(message).ConfigureAwait(false);
        return false;
    }
}
