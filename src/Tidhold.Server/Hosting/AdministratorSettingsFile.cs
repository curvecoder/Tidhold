using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Json;

namespace Tidhold.Server.Hosting;

/// <summary>
/// The administrator's settings file, named by the TIDHOLD_SETTINGS environment variable. It lives outside every release,
/// so that updates keep it (ADR 0012), and sits between appsettings.json and the environment variables.
/// </summary>
internal static class AdministratorSettingsFile
{
    public const string VariableName = "TIDHOLD_SETTINGS";

    public static void Add(IConfigurationBuilder configuration, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"The settings file {path}, named by the {VariableName} environment variable, does not exist.");
        }

        var source = new JsonConfigurationSource { Path = Path.GetFullPath(path), Optional = false, ReloadOnChange = false };
        source.ResolveFileProvider();
        // The web host reads DOTNET_ and ASPNETCORE_ variables before appsettings.json and the application's own ones
        // after it: the file goes right before the last variables source, so that it overrides appsettings.json and a
        // variable overrides it.
        var variables = configuration.Sources.ToList().FindLastIndex(existing => existing is EnvironmentVariablesConfigurationSource);
        configuration.Sources.Insert(variables < 0 ? configuration.Sources.Count : variables, source);
    }
}
