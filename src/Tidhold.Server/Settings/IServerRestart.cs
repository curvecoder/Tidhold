using Microsoft.Extensions.Options;

namespace Tidhold.Server.Settings;

/// <summary>Stops the server so that its service manager starts it again, for settings read only at start.</summary>
internal interface IServerRestart
{
    void Request();
}

/// <summary>Ends the process with <see cref="SettingsOptions.RestartExitCode"/>: systemd (<c>Restart=on-failure</c>) starts it again.</summary>
internal sealed class ServerRestart(IHostApplicationLifetime lifetime, IOptions<SettingsOptions> options) : IServerRestart
{
    public void Request()
    {
        Environment.ExitCode = options.Value.RestartExitCode;
        lifetime.StopApplication();
    }
}
