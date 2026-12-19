using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>Runs the service manager command of the settings for each action, never through a shell.</summary>
internal sealed class CommandServiceControl(IOptions<ReleasesOptions> options) : IServiceControl
{
    public async Task<string?> RunAsync(ServiceAction action, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var command = action switch
        {
            ServiceAction.Restart => settings.RestartCommand,
            ServiceAction.Stop => settings.StopCommand,
            _ => settings.StartCommand,
        };
        var start = new ProcessStartInfo(command[0]) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in command.Skip(1))
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            return $"{command[0]} could not be started: {exception.Message}";
        }

        var errors = process.StandardError.ReadToEndAsync(cancellationToken);
        var lines = process.StandardOutput.ReadToEndAsync(cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(settings.CommandTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            return $"{string.Join(' ', command)} took longer than {settings.CommandTimeout} and was stopped.";
        }

        var said = $"{await errors.ConfigureAwait(false)}{await lines.ConfigureAwait(false)}".Trim();
        return process.ExitCode == 0 ? null : $"{string.Join(' ', command)} exited with code {process.ExitCode}: {said}";
    }
}
