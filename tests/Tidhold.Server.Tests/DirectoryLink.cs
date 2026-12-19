using System.Diagnostics;

namespace Tidhold.Server.Tests;

/// <summary>
/// Creates a link to a directory. Windows grants symbolic links to administrators only, so a junction is used there; both are
/// reparse points that lead outside the folder that holds them.
/// </summary>
internal static class DirectoryLink
{
    public static async Task CreateAsync(string link, string target, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "/c", "mklink", "/J", link, target })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("cmd.exe did not start.");
        await process.WaitForExitAsync(cancellationToken);
        if (process.ExitCode != 0 || !Directory.Exists(link))
        {
            throw new InvalidOperationException($"mklink /J failed with exit code {process.ExitCode}.");
        }
    }
}
