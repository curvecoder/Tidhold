using System.Runtime.InteropServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tidhold.Ctl;
using Tidhold.Ctl.Backups;
using Tidhold.Ctl.Nextcloud;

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
using var services = ControlServices.Build(configuration, new TerminalWriter(Console.Out));
try
{
    _ = services.GetRequiredService<IOptions<ReleasesOptions>>().Value;
    if (command.Verb is ControlVerb.Backup or ControlVerb.ListBackups or ControlVerb.EnableBackups or ControlVerb.DisableBackups or ControlVerb.Restore or ControlVerb.RestoreFiles)
    {
        _ = services.GetRequiredService<IOptions<BackupsOptions>>().Value;
    }

    if (command.Verb is ControlVerb.ImportNextcloud or ControlVerb.ImportNextcloudFiles)
    {
        _ = services.GetRequiredService<IOptions<BackupsOptions>>().Value;
        _ = services.GetRequiredService<IOptions<MigrationOptions>>().Value;
    }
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

// A closed SSH connection, or a machine that shuts down, stops the work the way Ctrl+C does: before a release is switched or
// data restored, not in the middle of it.
void StopOnSignal(PosixSignalContext signal)
{
    signal.Cancel = true;
    stop.Cancel();
}

using var hangup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, StopOnSignal);
using var termination = PosixSignalRegistration.Create(PosixSignal.SIGTERM, StopOnSignal);

// Copies and restored files are written by the service account only (ADR 0050): they get its owner without a chown, and
// a link planted in the data or the destination can never make root write elsewhere.
var asRoot = OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess;
if (command.Verb == ControlVerb.Backup && asRoot)
{
    return await OrInterruptedAsync(() => services.GetRequiredService<IServiceAccountRunner>().RunAsync(args, stop.Token)).ConfigureAwait(false);
}

if (command.Verb is ControlVerb.Backup or ControlVerb.RestoreFiles or ControlVerb.MarkScheduleOn or ControlVerb.MarkScheduleOff)
{
    OwnerOnlyFiles.RestrictToOwner();
    TerminalSession.Leave();
}

if (command.Verb == ControlVerb.ImportNextcloudFiles)
{
    // Its files go into a folder every account of the machine could otherwise read until they are sent.
    OwnerOnlyFiles.RestrictToOwner();
}

if (command.Verb is ControlVerb.Update or ControlVerb.Rollback && asRoot)
{
    OwnerOnlyFiles.AllowReading();
}

if (command.Verb is ControlVerb.MarkScheduleOn or ControlVerb.MarkScheduleOff && asRoot)
{
    await Console.Error.WriteLineAsync("This option runs as the service account. Run tidholdctl backup --enable or --disable instead.").ConfigureAwait(false);
    return 2;
}

if (command.Verb == ControlVerb.RestoreFiles && asRoot)
{
    await Console.Error.WriteLineAsync("restore-files runs as the service account. Run tidholdctl restore <copy> instead.").ConfigureAwait(false);
    return 2;
}

if ((command.Verb is ControlVerb.Restore or ControlVerb.EnableBackups or ControlVerb.DisableBackups) && OperatingSystem.IsLinux() && !asRoot)
{
    await Console.Error.WriteLineAsync("This command changes the service and must run as root, with sudo.").ConfigureAwait(false);
    return 2;
}

if (command.Verb is ControlVerb.ImportNextcloud or ControlVerb.ImportNextcloudFiles)
{
    return await OrInterruptedAsync(() => ImportNextcloudAsync(command, args, services, asRoot, stop.Token)).ConfigureAwait(false);
}

var deployer = services.GetRequiredService<ReleaseDeployer>();
try
{
    if (command is { Verb: ControlVerb.Update, Archive: null })
    {
        return await UpdateToLatestAsync(services, asRoot, stop.Token).ConfigureAwait(false);
    }

    var succeeded = command.Verb switch
    {
        ControlVerb.CanUpdateTo => await AllowsUpdateAsync(services.GetRequiredService<ReleaseLayout>(), command.Version ?? string.Empty).ConfigureAwait(false),
        ControlVerb.Update when command.Archive is { } archive => await deployer.UpdateAsync(archive, stop.Token, command.AllowDowngrade).ConfigureAwait(false),
        ControlVerb.Rollback => await deployer.RollbackAsync(command.RestoreDatabase, stop.Token).ConfigureAwait(false),
        ControlVerb.Prune => await deployer.PruneAsync(stop.Token).ConfigureAwait(false),
        ControlVerb.ClearAllowedNetworks => await services.GetRequiredService<AllowedNetworksClearer>().ClearAsync(command.NetworkLists, stop.Token).ConfigureAwait(false),
        ControlVerb.Lockdown or ControlVerb.LiftLockdown =>
            await services.GetRequiredService<LockdownRequester>().RequestAsync(command.Verb == ControlVerb.Lockdown, stop.Token).ConfigureAwait(false),
        ControlVerb.RecoverAdministrator =>
            await services.GetRequiredService<AdministratorRecoverer>().RecoverAsync(command.UserName ?? string.Empty, command.MakeAdministrator, stop.Token).ConfigureAwait(false),
        ControlVerb.Backup => await services.GetRequiredService<BackupWriter>().WriteAsync(stop.Token).ConfigureAwait(false),
        ControlVerb.ListBackups => await ListBackupsAsync(services.GetRequiredService<BackupCatalog>(), stop.Token).ConfigureAwait(false),
        ControlVerb.EnableBackups => await services.GetRequiredService<BackupScheduler>().EnableAsync(stop.Token).ConfigureAwait(false),
        ControlVerb.DisableBackups => await services.GetRequiredService<BackupScheduler>().DisableAsync(stop.Token).ConfigureAwait(false),
        ControlVerb.MarkScheduleOn or ControlVerb.MarkScheduleOff =>
            await services.GetRequiredService<BackupStatusRecorder>().MarkScheduleAsync(command.Verb == ControlVerb.MarkScheduleOff ? services.GetRequiredService<TimeProvider>().GetUtcNow() : null, stop.Token).ConfigureAwait(false),
        ControlVerb.Restore =>
            await services.GetRequiredService<RestoreCoordinator>().RestoreAsync(command.Copy ?? string.Empty, command.Force, stop.Token).ConfigureAwait(false),
        ControlVerb.RestoreFiles =>
            await services.GetRequiredService<BackupRestorer>().RestoreAsync(command.Copy ?? string.Empty, command.Force, stop.Token).ConfigureAwait(false),
        _ => await ShowStatusAsync(deployer, stop.Token).ConfigureAwait(false),
    };
    return ExitCodeOf(succeeded, services);
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
{
    // A file of the installation could not be read or written: say which, and let the administrator run status.
    await Console.Error.WriteLineAsync($"The operation stopped: {exception.Message} Run tidholdctl status to see where it stands.").ConfigureAwait(false);
    return 1;
}

catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    await services.GetRequiredService<TextWriter>().WriteLineAsync("Interrupted. Run tidholdctl status to see where it stands.").ConfigureAwait(false);
    return 1;
}

// Root must know that the files are a mix of two moments: it then leaves the server stopped.
int ExitCodeOf(bool succeeded, ServiceProvider services)
{
    if (command.Verb == ControlVerb.RestoreFiles && services.GetRequiredService<BackupRestorer>().StoppedHalfWay)
    {
        return RestoreCoordinator.HalfWayExitCode;
    }

    return succeeded ? 0 : 1;
}

async Task<int> OrInterruptedAsync(Func<Task<int>> work)
{
    try
    {
        return await work().ConfigureAwait(false);
    }
    catch (OperationCanceledException) when (stop.IsCancellationRequested)
    {
        await services.GetRequiredService<TextWriter>().WriteLineAsync("Interrupted.").ConfigureAwait(false);
        return 1;
    }
}

static async Task<int> UpdateToLatestAsync(ServiceProvider services, bool asRoot, CancellationToken cancellationToken)
{
    if (!asRoot)
    {
        await Console.Error.WriteLineAsync("This command installs a release and must run as root on Linux, with sudo.").ConfigureAwait(false);
        return 2;
    }

    return await services.GetRequiredService<ReleaseScriptRunner>().RunAsync(cancellationToken).ConfigureAwait(false);
}

static async Task<bool> AllowsUpdateAsync(ReleaseLayout layout, string version)
{
    if (layout.FindRefusal(version) is not { } refusal)
    {
        return true;
    }

    await Console.Error.WriteLineAsync($"{refusal} Nothing was changed.").ConfigureAwait(false);
    return false;
}

static async Task<bool> ShowStatusAsync(ReleaseDeployer deployer, CancellationToken cancellationToken)
{
    await deployer.StatusAsync(cancellationToken).ConfigureAwait(false);
    return true;
}

static async Task<bool> ListBackupsAsync(BackupCatalog catalog, CancellationToken cancellationToken)
{
    await catalog.ListAsync(cancellationToken).ConfigureAwait(false);
    return true;
}

// import-nextcloud reads Nextcloud and asks the server as root, then copies the files as the service account, which owns the
// homes (ADR 0052). The password and the token go to the child in its environment, which only root and that account can
// read, never on a command line, which every account sees.
static async Task<int> ImportNextcloudAsync(ControlCommand command, string[] args, ServiceProvider services, bool asRoot, CancellationToken cancellationToken)
{
    const string passwordVariable = "TIDHOLD_NEXTCLOUD_PASSWORD";
    const string tokenVariable = "TIDHOLD_IMPORT_TOKEN";
    var (address, error) = NextcloudAddress.Parse(command.Address ?? string.Empty, command.AllowHttp);
    if (address is null)
    {
        await Console.Error.WriteLineAsync(error).ConfigureAwait(false);
        return 2;
    }

    var userName = command.UserName ?? string.Empty;
    if (command.Verb == ControlVerb.ImportNextcloudFiles)
    {
        if (asRoot)
        {
            await Console.Error.WriteLineAsync("import-nextcloud-files runs as the service account. Run tidholdctl import-nextcloud instead.").ConfigureAwait(false);
            return 2;
        }

        TerminalSession.Leave();
        if (Environment.GetEnvironmentVariable(passwordVariable) is not { Length: > 0 } childPassword || Environment.GetEnvironmentVariable(tokenVariable) is not { Length: > 0 } childToken)
        {
            await Console.Error.WriteLineAsync("import-nextcloud-files is started by tidholdctl import-nextcloud. Run that command instead.").ConfigureAwait(false);
            return 2;
        }

        var copied = await services.GetRequiredService<NextcloudFileCopier>().CopyAsync(new NextcloudServer(address, userName, childPassword), childToken, cancellationToken).ConfigureAwait(false);
        return copied ? 0 : 1;
    }

    if (OperatingSystem.IsLinux() && !asRoot)
    {
        await Console.Error.WriteLineAsync("This command restarts the service and must run as root, with sudo.").ConfigureAwait(false);
        return 2;
    }

    var password = await ReadAppPasswordAsync(passwordVariable, userName).ConfigureAwait(false);
    if (password.Length == 0)
    {
        await Console.Error.WriteLineAsync("No app password was given. Create one in Nextcloud, under Personal settings, Security.").ConfigureAwait(false);
        return 2;
    }

    var server = new NextcloudServer(address, userName, password);
    if (await services.GetRequiredService<NextcloudImporter>().RequestAsync(server, command.Into, cancellationToken).ConfigureAwait(false) is not { } token)
    {
        return 1;
    }

    if (!asRoot)
    {
        // Outside Linux there is no service account to switch to: the files are copied by this process.
        return await services.GetRequiredService<NextcloudFileCopier>().CopyAsync(server, token, cancellationToken).ConfigureAwait(false) ? 0 : 1;
    }

    Environment.SetEnvironmentVariable(passwordVariable, password);
    Environment.SetEnvironmentVariable(tokenVariable, token);
    return await services.GetRequiredService<IServiceAccountRunner>().RunAsync(["import-nextcloud-files", .. args.Skip(1)], cancellationToken).ConfigureAwait(false);
}

// From the environment for a script, from the standard input when it is piped, otherwise typed without being shown.
static async Task<string> ReadAppPasswordAsync(string variable, string userName)
{
    if (Environment.GetEnvironmentVariable(variable) is { Length: > 0 } fromEnvironment)
    {
        return fromEnvironment;
    }

    if (Console.IsInputRedirected)
    {
        return (await Console.In.ReadLineAsync().ConfigureAwait(false) ?? string.Empty).Trim();
    }

    await Console.Error.WriteAsync($"App password of {userName} in Nextcloud: ").ConfigureAwait(false);
    var typed = new System.Text.StringBuilder();
    for (var key = Console.ReadKey(intercept: true); key.Key != ConsoleKey.Enter; key = Console.ReadKey(intercept: true))
    {
        if (key.Key == ConsoleKey.Backspace)
        {
            typed.Length = Math.Max(0, typed.Length - 1);
        }
        else if (!char.IsControl(key.KeyChar))
        {
            typed.Append(key.KeyChar);
        }
    }

    await Console.Error.WriteLineAsync().ConfigureAwait(false);
    return typed.ToString().Trim();
}
