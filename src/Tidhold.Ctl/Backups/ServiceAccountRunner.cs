using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Runs tidholdctl again through <see cref="BackupsOptions.ServiceAccountCommand"/>, runuser by default, with the same
/// environment. A backup can take hours on a slow disk, so no time limit applies: its lines are copied to the console as
/// they come.
/// </summary>
/// <remarks>
/// The child reads data the service account can change, the live database and the copies, so it gets no stream of root's
/// terminal. With one, code running as that account could push keystrokes into root's shell (TIOCSTI). Its input is closed
/// at once, and its output and errors go through pipes. The child then leaves root's session (<see cref="TerminalSession"/>),
/// so that it cannot open the terminal by its name either.
/// </remarks>
internal sealed class ServiceAccountRunner(IOptions<BackupsOptions> options, TextWriter output) : IServiceAccountRunner
{
    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var command = options.Value.ServiceAccountCommand;
        if (command.Length == 0 || Environment.ProcessPath is not { } self)
        {
            await output.WriteLineAsync($"Set {BackupsOptions.SectionName}:ServiceAccountCommand to the command that runs a program as the service account.").ConfigureAwait(false);
            return 1;
        }

        using var process = new Process { StartInfo = StartInfoOf(command, self, arguments) };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            await output.WriteLineAsync($"{command[0]} could not be started: {exception.Message}").ConfigureAwait(false);
            return 1;
        }

        process.StandardInput.Close();
        using var writing = new SemaphoreSlim(1, 1);
        try
        {
            await Task.WhenAll(
                CopyLinesAsync(process.StandardOutput, writing, cancellationToken),
                CopyLinesAsync(process.StandardError, writing, cancellationToken),
                process.WaitForExitAsync(cancellationToken)).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The child left the session of the terminal, so Ctrl+C no longer reaches it: it is stopped here. A copy it
            // leaves half-written is removed by the next backup.
            process.Kill(entireProcessTree: true);
            throw;
        }

        return process.ExitCode;
    }

    /// <summary>How the child is started: <paramref name="command"/>, then tidholdctl itself, then <paramref name="arguments"/>.</summary>
    public static ProcessStartInfo StartInfoOf(IReadOnlyList<string> command, string self, IReadOnlyList<string> arguments)
    {
        // The service account may not enter the folder root started from, so the child starts in the program's own folder.
        var start = new ProcessStartInfo(command[0])
        {
            UseShellExecute = false,
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in command.Skip(1).Append(self).Concat(arguments))
        {
            start.ArgumentList.Add(argument);
        }

        return start;
    }

    // The output and the errors arrive on two pipes at once. One line is written at a time, so that lines never mix.
    private async Task CopyLinesAsync(StreamReader reader, SemaphoreSlim writing, CancellationToken cancellationToken)
    {
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            await writing.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await output.WriteLineAsync(line).ConfigureAwait(false);
            }
            finally
            {
                writing.Release();
            }
        }
    }
}
