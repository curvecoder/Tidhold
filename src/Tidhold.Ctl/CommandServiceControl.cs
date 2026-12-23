using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>Runs the service manager command of the settings for each action, never through a shell.</summary>
internal sealed class CommandServiceControl(IOptions<ReleasesOptions> options) : IServiceControl
{
    private readonly ProcessCommandRunner _commands = new(options);

    public Task<string?> RunAsync(ServiceAction action, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var command = action switch
        {
            ServiceAction.Restart => settings.RestartCommand,
            ServiceAction.Stop => settings.StopCommand,
            _ => settings.StartCommand,
        };
        return _commands.RunAsync(command, cancellationToken);
    }
}
