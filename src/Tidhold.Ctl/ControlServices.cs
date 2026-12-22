using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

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
            .Validate(options => Uri.TryCreate(options.ServerAddress, UriKind.Absolute, out var address) && address.Scheme is "http" or "https", $"The setting {section}:ServerAddress must be an http or https address.")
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
            .Validate(options => Path.IsPathFullyQualified(options.AllowedNetworksClearFile), $"The setting {section}:AllowedNetworksClearFile must be a full path.");
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(output);
        services.AddSingleton(provider => new HttpClient { BaseAddress = ServerAddressResolver.Resolve(provider.GetRequiredService<IOptions<ReleasesOptions>>().Value) });
        services.AddSingleton<ReleaseLayout>();
        services.AddSingleton<ReleaseExtractor>();
        services.AddSingleton<DatabaseRestorer>();
        services.AddSingleton<IServiceControl, CommandServiceControl>();
        services.AddSingleton<IServerProbe, HttpServerProbe>();
        services.AddSingleton<UpdateFailureRecorder>();
        services.AddSingleton<ReleaseDeployer>();
        services.AddSingleton<AllowedNetworksClearer>();
        return services.BuildServiceProvider();
    }

    // A program named without its folder would be looked up in the current folder too, which tidholdctl, run as root,
    // must never trust.
    private static bool IsCommand(string[] command) => command.Length > 0 && !string.IsNullOrWhiteSpace(command[0]) && Path.IsPathRooted(command[0]);
}
