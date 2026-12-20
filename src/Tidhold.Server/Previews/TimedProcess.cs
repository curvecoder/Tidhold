using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Tidhold.Server.Previews;

/// <summary>
/// Runs a helper program (LibreOffice, the thumbnail process) within a time limit. Its output is drained so that a chatty
/// program never blocks on a full pipe, and the start of its error output is kept for the log.
/// </summary>
internal static class TimedProcess
{
    // Enough for the reason a helper gives, while a program that writes without end cannot fill the server's memory.
    public const int KeptErrorCharacters = 2000;

    public static async Task<TimedProcessOutcome> RunAsync(ProcessStartInfo start, TimeSpan timeout, CancellationToken cancellationToken)
    {
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        using var process = new Process { StartInfo = start };
        var error = new StringBuilder();
        process.ErrorDataReceived += (_, line) => Keep(error, line.Data);
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            return new TimedProcessOutcome(TimedProcessState.NotStarted, -1, exception.Message);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            // Returns once the program has exited and its redirected outputs are read to the end.
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            process.Kill(entireProcessTree: true);
            return new TimedProcessOutcome(TimedProcessState.TimedOut, -1, Read(error));
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }

        return new TimedProcessOutcome(TimedProcessState.Exited, process.ExitCode, Read(error));
    }

    private static void Keep(StringBuilder error, string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (error)
        {
            if (error.Length < KeptErrorCharacters)
            {
                error.AppendLine(line);
            }
        }
    }

    private static string Read(StringBuilder error)
    {
        lock (error)
        {
            var text = error.ToString().Trim();
            return text.Length > KeptErrorCharacters ? text[..KeptErrorCharacters] : text;
        }
    }
}

/// <summary>How a helper program ended.</summary>
internal enum TimedProcessState
{
    NotStarted,
    TimedOut,
    Exited,
}

/// <summary>How a helper program ended, its exit code and the start of its error output.</summary>
internal sealed record TimedProcessOutcome(TimedProcessState State, int ExitCode, string Error);
