using System.Diagnostics;

namespace Tidhold.Ctl.Tests;

/// <summary>Creates a link to a folder: a junction on Windows, which needs no administrator rights, a symbolic link elsewhere.</summary>
internal static class FolderLink
{
    public static void Create(string link, string target)
    {
        Directory.CreateDirectory(target);
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        foreach (var argument in new[] { "/c", "mklink", "/J", link, target })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("cmd.exe did not start.");
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"mklink /J {link} failed with exit code {process.ExitCode}.");
        }
    }
}
