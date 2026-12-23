using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>Runs programs of the system, never through a shell, bounded by <see cref="ReleasesOptions.CommandTimeout"/>.</summary>
internal sealed class ProcessCommandRunner(IOptions<ReleasesOptions> options) : ICommandRunner
{
    public async Task<string?> RunAsync(IReadOnlyList<string> command, CancellationToken cancellationToken)
    {
        var timeLimit = options.Value.CommandTimeout;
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
        timeout.CancelAfter(timeLimit);
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            return $"{string.Join(' ', command)} took longer than {timeLimit} and was stopped.";
        }

        var said = $"{await errors.ConfigureAwait(false)}{await lines.ConfigureAwait(false)}".Trim();
        return process.ExitCode == 0 ? null : $"{string.Join(' ', command)} exited with code {process.ExitCode}: {said}";
    }
}
