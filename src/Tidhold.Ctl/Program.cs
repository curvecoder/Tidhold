using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tidhold.Ctl;

// Composition root and presentation of the tool: the only place that touches the console (charter Rule 9).
var command = ControlCommandLine.Parse(args);
if (command is null)
{
    await Console.Error.WriteLineAsync(ControlCommandLine.Usage).ConfigureAwait(false);
    return 2;
}

// Defaults shipped with the release, then the administrator's file, which survives updates, then the environment.
var settings = new ConfigurationBuilder().AddJsonFile(Path.Combine(AppContext.BaseDirectory, "tidholdctl.json"), optional: false);
if (Environment.GetEnvironmentVariable("TIDHOLDCTL_SETTINGS") is { Length: > 0 } administratorFile)
{
    settings.AddJsonFile(administratorFile, optional: false);
}

var configuration = settings.AddEnvironmentVariables().Build();
using var services = ControlServices.Build(configuration, Console.Out);
try
{
    _ = services.GetRequiredService<IOptions<ReleasesOptions>>().Value;
}
catch (OptionsValidationException exception)
{
    await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
    return 2;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, cancel) =>
{
    cancel.Cancel = true;
    stop.Cancel();
};
var deployer = services.GetRequiredService<ReleaseDeployer>();
try
{
    var succeeded = command.Verb switch
    {
        ControlVerb.Update => await deployer.UpdateAsync(command.Archive ?? string.Empty, stop.Token, command.AllowDowngrade).ConfigureAwait(false),
        ControlVerb.Rollback => await deployer.RollbackAsync(command.RestoreDatabase, stop.Token).ConfigureAwait(false),
        ControlVerb.Prune => await deployer.PruneAsync(stop.Token).ConfigureAwait(false),
        ControlVerb.ClearAllowedNetworks => await services.GetRequiredService<AllowedNetworksClearer>().ClearAsync(command.NetworkLists, stop.Token).ConfigureAwait(false),
        ControlVerb.Lockdown or ControlVerb.LiftLockdown =>
            await services.GetRequiredService<LockdownRequester>().RequestAsync(command.Verb == ControlVerb.Lockdown, stop.Token).ConfigureAwait(false),
        ControlVerb.RecoverAdministrator =>
            await services.GetRequiredService<AdministratorRecoverer>().RecoverAsync(command.UserName ?? string.Empty, command.MakeAdministrator, stop.Token).ConfigureAwait(false),
        _ => await ShowStatusAsync(deployer, stop.Token).ConfigureAwait(false),
    };
    return succeeded ? 0 : 1;
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
    // A file of the installation could not be read or written: say which, and let the administrator run status.
    await Console.Error.WriteLineAsync($"The operation stopped: {exception.Message} Run tidholdctl status to see where it stands.").ConfigureAwait(false);
    return 1;
}

static async Task<bool> ShowStatusAsync(ReleaseDeployer deployer, CancellationToken cancellationToken)
{
    await deployer.StatusAsync(cancellationToken).ConfigureAwait(false);
    return true;
}
