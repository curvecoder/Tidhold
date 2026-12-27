using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Tidhold.Ctl.Backups;
using Tidhold.Ctl.Nextcloud;

namespace Tidhold.Ctl;

/// <summary>Builds the services of tidholdctl from its settings, which are validated when first read.</summary>
internal static class ControlServices
{
    public static ServiceProvider Build(IConfiguration configuration, TextWriter output)
    {
        const string section = ReleasesOptions.SectionName;
        var services = new ServiceCollection();
        services.AddOptions<ReleasesOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => Path.IsPathFullyQualified(options.InstallDirectory), $"The setting {section}:InstallDirectory must be a full path.")
            .Validate(options => IsWebAddress(options.ServerAddress), $"The setting {section}:ServerAddress must be an http or https address.")
            .Validate(options => Path.IsPathFullyQualified(options.ServerSettingsFile), $"The setting {section}:ServerSettingsFile must be a full path.")
            .Validate(options => IsCommand(options.RestartCommand), $"The setting {section}:RestartCommand must name a program by its full path, then its arguments.")
            .Validate(options => IsCommand(options.StopCommand), $"The setting {section}:StopCommand must name a program by its full path, then its arguments.")
            .Validate(options => IsCommand(options.StartCommand), $"The setting {section}:StartCommand must name a program by its full path, then its arguments.")
            .Validate(options => options.CommandTimeout > TimeSpan.Zero, $"The setting {section}:CommandTimeout must be longer than zero.")
            .Validate(options => options.ReadyTimeout > TimeSpan.Zero, $"The setting {section}:ReadyTimeout must be longer than zero.")
            .Validate(options => options.ReadyPollInterval > TimeSpan.Zero, $"The setting {section}:ReadyPollInterval must be longer than zero.")
            .Validate(options => options.RequestTimeout > TimeSpan.Zero, $"The setting {section}:RequestTimeout must be longer than zero.")
            .Validate(options => options.ReleasesToKeep >= 0, $"The setting {section}:ReleasesToKeep must be zero or more.")
            .Validate(options => options.MaximumArchiveSize > 0, $"The setting {section}:MaximumArchiveSize must be a number of bytes above zero.")
            .Validate(options => Path.IsPathFullyQualified(options.DatabaseFile), $"The setting {section}:DatabaseFile must be a full path.")
            .Validate(options => Path.IsPathFullyQualified(options.BackupDirectory), $"The setting {section}:BackupDirectory must be a full path.")
            .Validate(options => Path.IsPathFullyQualified(options.AllowedNetworksClearFile), $"The setting {section}:AllowedNetworksClearFile must be a full path.")
            .Validate(options => Path.IsPathFullyQualified(options.LockdownRequestFile), $"The setting {section}:LockdownRequestFile must be a full path.")
            .Validate(options => Path.IsPathFullyQualified(options.AdministratorRecoveryRequestFile), $"The setting {section}:AdministratorRecoveryRequestFile must be a full path.")
            .Validate(
                options => options.RecoveryLinkLifetime > TimeSpan.Zero && options.RecoveryLinkLifetime <= ReleasesOptions.MaximumRecoveryLinkLifetime,
                $"The setting {section}:RecoveryLinkLifetime must be longer than zero and one day at most, as the server refuses longer links by default.")
            .Validate(options => options.PublicAddress.Length == 0 || IsWebAddress(options.PublicAddress), $"The setting {section}:PublicAddress must be empty or an http or https address.");
        AddBackupsOptions(services, configuration);
        AddMigrationOptions(services, configuration);
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(output);
        services.AddSingleton(provider => new HttpClient { BaseAddress = ServerAddressResolver.Resolve(provider.GetRequiredService<IOptions<ReleasesOptions>>().Value) });
        services.AddSingleton<ReleaseLayout>();
        services.AddSingleton<ReleaseExtractor>();
        services.AddSingleton<DatabaseRestorer>();
        services.AddSingleton<IServiceControl, CommandServiceControl>();
        services.AddSingleton<IServerProbe, HttpServerProbe>();
        services.AddSingleton<UpdateFailureRecorder>();
        services.AddSingleton<ReleaseScriptRunner>();
        services.AddSingleton<ReleaseDeployer>();
        services.AddSingleton<AllowedNetworksClearer>();
        services.AddSingleton<LockdownRequester>();
        services.AddSingleton<AdministratorRecoverer>();
        services.AddSingleton<IFileLinker, LinuxFileLinker>();
        services.AddSingleton<TreeCopier>();
        services.AddSingleton<BackupCatalog>();
        services.AddSingleton<BackupStatusRecorder>();
        services.AddSingleton<BackupWriter>();
        services.AddSingleton<BackupRestorer>();
        services.AddSingleton<ICommandRunner, ProcessCommandRunner>();
        services.AddSingleton<BackupScheduler>();
        services.AddSingleton<IServiceAccountRunner, ServiceAccountRunner>();
        services.AddSingleton<RestoreCoordinator>();

        // Redirects are not followed: the app password would go along to wherever Nextcloud sends, and the message of the
        // client gives the administrator the address to use instead.
        services.AddSingleton<HttpMessageHandler>(_ => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddSingleton<NextcloudClientFactory>();
        services.AddSingleton<NextcloudImporter>();
        services.AddSingleton<NextcloudFileCopier>();
        return services.BuildServiceProvider();
    }

    private static void AddMigrationOptions(ServiceCollection services, IConfiguration configuration)
    {
        const string migration = MigrationOptions.SectionName;
        services.AddOptions<MigrationOptions>()
            .Bind(configuration.GetSection(migration))
            .Validate(options => Path.IsPathFullyQualified(options.NextcloudImportRequestFile), $"The setting {migration}:NextcloudImportRequestFile must be a full path.")
            .Validate(options => options.MaximumRequestBytes > 0, $"The setting {migration}:MaximumRequestBytes must be a number of bytes above zero.")
            .Validate(options => options.InvitationLinkLifetime > TimeSpan.Zero, $"The setting {migration}:InvitationLinkLifetime must be longer than zero.")
            .Validate(options => options.RequestTimeout > TimeSpan.Zero, $"The setting {migration}:RequestTimeout must be longer than zero.")
            .Validate(options => options.MaximumListingBytes > 0, $"The setting {migration}:MaximumListingBytes must be a number of bytes above zero.")
            .Validate(options => options.MaximumFolderDepth > 0, $"The setting {migration}:MaximumFolderDepth must be above zero.");
    }

    private static void AddBackupsOptions(ServiceCollection services, IConfiguration configuration)
    {
        const string backups = BackupsOptions.SectionName;
        services.AddOptions<BackupsOptions>()
            .Bind(configuration.GetSection(backups))
            .Validate(
                options => options.Destination.Length == 0 || (Path.IsPathFullyQualified(options.Destination) && IsUnitValue(options.Destination)),
                $"The setting {backups}:Destination must be empty or a full path without spaces, quotes, backslashes or percent signs.")
            .Validate(options => options.CopiesToKeep >= 1, $"The setting {backups}:CopiesToKeep must be one or more.")
            .Validate(options => options.CheckSampleSize >= 0, $"The setting {backups}:CheckSampleSize must be zero or more.")
            .Validate(options => IsCalendar(options.Schedule), $"The setting {backups}:Schedule must be a systemd calendar event, such as *-*-* 03:30:00.")
            .Validate(options => Path.IsPathFullyQualified(options.KeysDirectory), $"The setting {backups}:KeysDirectory must be a full path.")
            .Validate(options => options.SettingsPaths.All(Path.IsPathFullyQualified), $"The setting {backups}:SettingsPaths must list full paths.")
            .Validate(options => IsCommand(options.ServiceAccountCommand), $"The setting {backups}:ServiceAccountCommand must name a program by its full path, then its arguments.")
            .Validate(options => Path.IsPathFullyQualified(options.SystemdDirectory), $"The setting {backups}:SystemdDirectory must be a full path.")
            .Validate(options => Path.IsPathRooted(options.SystemctlPath), $"The setting {backups}:SystemctlPath must be a full path.");
    }

    private static bool IsWebAddress(string text) => Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Scheme is "http" or "https";

    // A program named without its folder would be looked up in the current folder too, which tidholdctl, run as root,
    // must never trust.
    private static bool IsCommand(string[] command) => command.Length > 0 && !string.IsNullOrWhiteSpace(command[0]) && Path.IsPathRooted(command[0]);

    // The destination and the schedule are written into systemd drop-in files by backup --enable. A line break would add
    // a directive of its own, and spaces, quotes, backslashes and percent signs have a meaning there.
    private static bool IsUnitValue(string text) =>
        !text.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character is '"' or '\'' or '%' || (character == '\\' && !OperatingSystem.IsWindows()));

    private static bool IsCalendar(string text) =>
        text.Trim().Length > 0 && text.All(character => char.IsAsciiLetterOrDigit(character) || character is '*' or ':' or '/' or ',' or '.' or '~' or ' ' or '+' or '-');
}
