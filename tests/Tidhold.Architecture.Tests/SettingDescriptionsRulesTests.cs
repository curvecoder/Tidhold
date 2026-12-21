using System.Text.Json;
using AwesomeAssertions;
using Tidhold.Server.Settings;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// Every setting of the administration screen carries a short description in each interface language, kept in the
/// interface's translation files (ADR 0037).
/// </summary>
public sealed class SettingDescriptionsRulesTests
{
    private const string DescriptionPrefix = "settings.description.";

    public static TheoryData<string> LocaleFiles => new(Directory.EnumerateFiles(LocaleDirectory, "*.json").Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal));

    private static string LocaleDirectory => Path.Combine(SolutionDirectory.Path, "web", "src", "locales");

    [Theory]
    [MemberData(nameof(LocaleFiles))]
    public void LocaleFile_WhenASettingIsInTheCatalog_DescribesIt(string file)
    {
        var descriptions = DescriptionsOf(file);

        var missing = new SettingsCatalog().All.Select(setting => setting.Key).Where(key => !descriptions.ContainsKey(key)).ToList();

        missing.Should().BeEmpty($"web/src/locales/{file} needs a {DescriptionPrefix}<key> text for each setting of the administration");
    }

    [Theory]
    [MemberData(nameof(LocaleFiles))]
    public void LocaleFile_WhenRead_DescribesNoRemovedSetting(string file)
    {
        var declared = new SettingsCatalog().All.Select(setting => setting.Key).ToHashSet(StringComparer.Ordinal);

        var removed = DescriptionsOf(file).Keys.Where(key => !declared.Contains(key)).ToList();

        removed.Should().BeEmpty($"web/src/locales/{file} must not describe settings the server no longer has");
    }

    [Theory]
    [MemberData(nameof(LocaleFiles))]
    public void LocaleFile_WhenASettingIsDescribed_HoldsText(string file)
    {
        var empty = DescriptionsOf(file).Where(description => string.IsNullOrWhiteSpace(description.Value)).Select(description => description.Key).ToList();

        empty.Should().BeEmpty($"each description of web/src/locales/{file} must say what its setting does");
    }

    private static Dictionary<string, string> DescriptionsOf(string file)
    {
        var texts = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(LocaleDirectory, file)))
            ?? new Dictionary<string, string>(StringComparer.Ordinal);
        return texts.Where(text => text.Key.StartsWith(DescriptionPrefix, StringComparison.Ordinal))
            .ToDictionary(text => text.Key[DescriptionPrefix.Length..], text => text.Value, StringComparer.Ordinal);
    }
}
