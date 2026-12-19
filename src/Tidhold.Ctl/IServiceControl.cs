namespace Tidhold.Ctl;

/// <summary>What tidholdctl asks of the service manager.</summary>
internal enum ServiceAction
{
    Restart,
    Stop,
    Start,
}

/// <summary>Runs the service manager's commands (systemctl by default).</summary>
internal interface IServiceControl
{
    /// <summary>Runs the command of the settings for <paramref name="action"/>.</summary>
    /// <returns>The reason the action failed, or null when it succeeded.</returns>
    Task<string?> RunAsync(ServiceAction action, CancellationToken cancellationToken);
}
