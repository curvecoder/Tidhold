using System.ComponentModel;
using System.Diagnostics;

namespace Tidhold.Ctl;

/// <summary>
/// Runs the <c>get-tidhold.sh</c> of the installed release, which finds the latest one, downloads it, checks its signature
/// and installs it. That release was checked when it was installed, so its script and the key written in it are trusted
/// (ADR 0064).
/// </summary>
internal sealed class ReleaseScriptRunner(ReleaseLayout layout, TextWriter output)
{
    // Asks the script to go on with the one of the release it downloads, once the signature is checked.
    private const string UseReleaseScript = "--use-release-script";

    /// <summary>Runs the script to its end.</summary>
    /// <returns>The exit code of the script, or 2 when there is none to run.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (layout.Current is not { } current)
        {
            await output.WriteLineAsync("No release is installed. Install Tidhold with get-tidhold.sh first.").ConfigureAwait(false);
            return 2;
        }

        var script = Path.Combine(layout.FolderOf(current), "deploy", "get-tidhold.sh");
        if (!File.Exists(script))
        {
            await output.WriteLineAsync($"{script} is missing. Give the release to install: tidholdctl update <archive>.").ConfigureAwait(false);
            return 2;
        }

        using var process = new Process { StartInfo = StartInfoOf(script) };
        try
        {
            process.Start();
        }
        catch (Win32Exception exception)
        {
            await output.WriteLineAsync($"{script} could not be started: {exception.Message}").ConfigureAwait(false);
            return 1;
        }

        // Ctrl+C reaches the script too, which removes its files before it ends: leaving first would hide how it ended.
        await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
        return process.ExitCode;
    }

    /// <summary>How the script is started. It keeps the terminal, since it may ask about the Office previews.</summary>
    public static ProcessStartInfo StartInfoOf(string script) => new("/bin/sh", [script, UseReleaseScript]) { UseShellExecute = false };
}
