using Microsoft.Extensions.Options;

namespace Tidhold.Server.Settings;

/// <summary>Stops the server so that its service manager starts it again, for settings read only at start.</summary>
internal interface IServerRestart
{
    void Request();

    /// <summary>What the process must answer to its service manager: 0 as long as no restart was asked for.</summary>
    int ExitCode { get; }
}

/// <summary>Ends the process with <see cref="SettingsOptions.RestartExitCode"/>: systemd (<c>Restart=on-failure</c>) starts it again.</summary>
internal sealed class ServerRestart(IHostApplicationLifetime lifetime, IOptions<SettingsOptions> options) : IServerRestart
{
    private int _exitCode;

    public int ExitCode => Volatile.Read(ref _exitCode);

    public void Request()
    {
        // Not Environment.ExitCode: the value the program returns replaces it, and systemd would see an ordinary stop.
        Volatile.Write(ref _exitCode, options.Value.RestartExitCode);
        lifetime.StopApplication();
    }
}
