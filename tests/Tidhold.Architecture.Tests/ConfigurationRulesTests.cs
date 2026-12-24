using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// Every value an administrator may need to change is a setting: declared in a settings class, present in
/// appsettings.json and described in the configuration reference in English and French (charter Rule 18).
/// </summary>
public sealed partial class ConfigurationRulesTests
{
    private const string SectionNameField = "SectionName";

    // Each program with settings: its assembly and the settings file shipped beside it.
    private static readonly (string Assembly, string File)[] SettingsSources =
    [
        ("Tidhold.Server", Path.Combine("src", "Tidhold.Server", "appsettings.json")),
        ("tidholdctl", Path.Combine("src", "Tidhold.Ctl", "tidholdctl.json")),
    ];

    public static TheoryData<string> SettingKeys => new(EnumerateSettingKeys());

    public static TheoryData<string> ReferenceDocuments => new("configuration.md", "configuration.fr.md");

    [Fact]
    public void SettingsClasses_WhenServerIsInspected_AreFound()
    {
        EnumerateSettingKeys().Should().NotBeEmpty("the rule would pass silently if no settings class were found");
    }

    [Theory]
    [MemberData(nameof(SettingKeys))]
    public void AppSettings_WhenSettingIsDeclared_ContainsItsKey(string key)
    {
        var file = EnumerateSettings().First(setting => string.Equals(setting.Key, key, StringComparison.Ordinal)).File;
        using var appSettings = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionDirectory.Path, file)));

        HasPath(appSettings.RootElement, key.Split(':')).Should().BeTrue($"{file} must show the setting {key} with its default value");
    }

    [Theory]
    [MemberData(nameof(SettingKeys))]
    public void ConfigurationReference_WhenSettingIsDeclared_DescribesItInBothLanguages(string key)
    {
        foreach (var document in new[] { "configuration.md", "configuration.fr.md" })
        {
            var content = File.ReadAllText(Path.Combine(SolutionDirectory.Path, "docs", document));

            content.Should().Contain($"`{key}`", $"docs/{document} must describe the setting {key}");
        }
    }

    [Theory]
    [MemberData(nameof(ReferenceDocuments))]
    public void ConfigurationReference_WhenRead_DescribesNoRemovedSetting(string document)
    {
        var declared = EnumerateSettingKeys().ToHashSet(StringComparer.Ordinal);
        var content = File.ReadAllText(Path.Combine(SolutionDirectory.Path, "docs", document));

        var documented = DocumentedKeyRegex().Matches(content).Select(match => match.Groups["key"].Value).Distinct(StringComparer.Ordinal);

        documented.Where(key => !declared.Contains(key)).Should().BeEmpty($"docs/{document} must not describe settings the server no longer reads");
    }

    [Fact]
    public void ProductionSources_OutsideSettingsClasses_ContainNoDurationOrAddress()
    {
        var sourceDirectory = Path.Combine(SolutionDirectory.Path, "src");
        var violations = Directory.EnumerateFiles(sourceDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsSettingsFile(file))
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (line, index))
                .Where(entry => !entry.line.TrimStart().StartsWith("//", StringComparison.Ordinal) && HardCodedValueRegex().IsMatch(entry.line))
                .Select(entry => $"{Path.GetRelativePath(SolutionDirectory.Path, file)}:{entry.index + 1}: {entry.line.Trim()}"))
            .ToList();

        violations.Should().BeEmpty("durations and addresses are settings: declare them in a *Options or *Settings class");
    }

    internal static List<string> EnumerateSettingKeys() =>
        EnumerateSettings().Select(setting => setting.Key).Order(StringComparer.Ordinal).ToList();

    private static IEnumerable<(string Key, string File)> EnumerateSettings() =>
        SettingsSources.SelectMany(source => Assembly.Load(source.Assembly).GetTypes()
            .Select(type => (type, section: type.GetField(SectionNameField, BindingFlags.Public | BindingFlags.Static)?.GetRawConstantValue() as string))
            .Where(entry => entry.section is not null)
            .SelectMany(entry => entry.type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => IsDictionary(property.PropertyType) ? entry.section : $"{entry.section}:{property.Name}"))
            .OfType<string>()
            .Select(key => (key, source.File)));

    // A dictionary setting is the section itself: its keys are chosen by the administrator.
    private static bool IsDictionary(Type type) => typeof(IDictionary).IsAssignableFrom(type);

    private static bool IsSettingsFile(string file)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        return name.EndsWith("Options", StringComparison.Ordinal) || name.EndsWith("Settings", StringComparison.Ordinal);
    }

    private static bool HasPath(JsonElement element, IEnumerable<string> segments)
    {
        var current = element;
        foreach (var segment in segments)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(segment, out current))
            {
                return false;
            }
        }

        return true;
    }

    [GeneratedRegex(@"TimeSpan\.From|""https?://", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HardCodedValueRegex();

    [GeneratedRegex(@"`(?<key>Tidhold:[A-Za-z0-9:]+)`", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DocumentedKeyRegex();
}
