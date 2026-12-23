using System.Runtime.InteropServices;

namespace Tidhold.Ctl.Backups;

/// <summary>
/// Moves the work of the service account to a session of its own, without a terminal (ADR 0050). Root's tidholdctl
/// already gives it no stream of the terminal, and leaving the session also stops it from opening the terminal by name
/// to push keystrokes into root's shell.
/// </summary>
internal static class TerminalSession
{
    /// <summary>Leaves the session and its terminal, on Linux, before any data is read.</summary>
    public static void Leave()
    {
        if (OperatingSystem.IsLinux())
        {
            // setsid fails only for a process that already leads its group, as under systemd's timer or a shell job.
            // Neither was started by root's tidholdctl, so the result changes nothing worth reporting.
            _ = SetSessionId();
        }
    }

    [DllImport("libc", EntryPoint = "setsid")]
    private static extern int SetSessionId();
}
