using Microsoft.Win32;

namespace Tidhold.Sync.Desktop.Desk;

/// <summary>Starts the application with the session of the user: a value of the registry on Windows, a file on Linux.</summary>
/// <param name="program">Full path of the application.</param>
/// <param name="autostartFolder">Folder where a Linux desktop looks for what it starts.</param>
/// <param name="registryKey">Key of the user where Windows looks for it.</param>
internal sealed class SessionStart(string program, string autostartFolder, string registryKey = SessionStart.UsualRegistryKey)
{
    /// <summary>Argument that starts the application without its window.</summary>
    public const string HiddenArgument = "--hidden";

    public const string UsualRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string ValueName = "Tidhold Sync";

    private string File => Path.Combine(autostartFolder, "tidhold-sync.desktop");

    public bool IsOn
    {
        get
        {
            if (!OperatingSystem.IsWindows())
            {
                return System.IO.File.Exists(File);
            }

            using var key = Registry.CurrentUser.OpenSubKey(registryKey);
            return key?.GetValue(ValueName) is not null;
        }
    }

    public void Set(bool isOn)
    {
        if (OperatingSystem.IsWindows())
        {
            using var key = Registry.CurrentUser.CreateSubKey(registryKey);
            if (isOn)
            {
                key.SetValue(ValueName, $"\"{program}\" {HiddenArgument}");
            }
            else
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
            }

            return;
        }

        if (!isOn)
        {
            System.IO.File.Delete(File);
            return;
        }

        Directory.CreateDirectory(autostartFolder);

        // Quoted as the desktop entry specification asks, for a path with spaces.
        var quoted = program.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
        System.IO.File.WriteAllText(File, $"[Desktop Entry]\nType=Application\nName=Tidhold Sync\nExec=\"{quoted}\" {HiddenArgument}\nTerminal=false\n");
    }
}
