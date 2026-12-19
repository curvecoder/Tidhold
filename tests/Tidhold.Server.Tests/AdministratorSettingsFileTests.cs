using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Tidhold.Server.Hosting;

namespace Tidhold.Server.Tests;

/// <summary>The settings file kept outside the releases (ADR 0012).</summary>
public sealed class AdministratorSettingsFileTests : IDisposable
{
    // A prefix of its own, so that no other test sees the variable this class sets.
    private const string Prefix = "TIDHOLD_ADMINISTRATOR_FILE_TESTS_";

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("tidhold-settings-");

    [Fact]
    public void Add_WhenTheFileSetsAValue_OverridesTheShippedDefault()
    {
        var configuration = Shipped(("Tidhold:Storage:DataDirectory", "/shipped"));

        AdministratorSettingsFile.Add(configuration, File("""{ "Tidhold": { "Storage": { "DataDirectory": "/var/lib/tidhold" } } }"""));

        configuration.Build()["Tidhold:Storage:DataDirectory"].Should().Be("/var/lib/tidhold");
    }

    [Fact]
    public void Add_WhenGivenTheWebApplicationBuilder_OverridesAppSettingsJson()
    {
        System.IO.File.WriteAllText(Path.Combine(directory.FullName, "appsettings.json"), """{ "Tidhold": { "Storage": { "DataDirectory": "" } } }""");
        var builder = Microsoft.AspNetCore.Builder.WebApplication.CreateBuilder(new Microsoft.AspNetCore.Builder.WebApplicationOptions { ContentRootPath = directory.FullName });

        AdministratorSettingsFile.Add(builder.Configuration, File("""{ "Tidhold": { "Storage": { "DataDirectory": "/var/lib/tidhold" } } }"""));

        builder.Configuration["Tidhold:Storage:DataDirectory"].Should().Be("/var/lib/tidhold");
    }

    [Fact]
    public void Add_WhenAnEnvironmentVariableSetsTheSameValue_KeepsTheVariable()
    {
        Environment.SetEnvironmentVariable(Prefix + "Tidhold__Database__FileName", "from-variable.db");
        var configuration = Shipped(("Tidhold:Database:FileName", "tidhold.db"));

        AdministratorSettingsFile.Add(configuration, File("""{ "Tidhold": { "Database": { "FileName": "from-file.db" } } }"""));

        configuration.Build()["Tidhold:Database:FileName"].Should().Be("from-variable.db");
    }

    [Fact]
    public void Add_WhenTheFileDoesNotExist_StopsAndNamesItAndTheVariable()
    {
        var missing = Path.Combine(directory.FullName, "missing.json");

        var add = () => AdministratorSettingsFile.Add(Shipped(), missing);

        add.Should().Throw<InvalidOperationException>().Which.Message.Should().Contain(missing).And.Contain(AdministratorSettingsFile.VariableName);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(Prefix + "Tidhold__Database__FileName", null);
        directory.Delete(recursive: true);
    }

    private static ConfigurationBuilder Shipped(params (string Key, string Value)[] values)
    {
        var configuration = new ConfigurationBuilder();
        configuration.AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)));
        configuration.AddEnvironmentVariables(Prefix);
        return configuration;
    }

    private string File(string content)
    {
        var path = Path.Combine(directory.FullName, "tidhold.json");
        System.IO.File.WriteAllText(path, content);
        return path;
    }
}
