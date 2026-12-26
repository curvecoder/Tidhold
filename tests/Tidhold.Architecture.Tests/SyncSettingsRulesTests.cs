using System.Text.Json;
using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>Every setting of Tidhold Sync is described in both languages with its default (charter Rule 18).</summary>
public sealed partial class SyncSettingsRulesTests
{
    [Theory]
    [InlineData("sync-configuration.md")]
    [InlineData("sync-configuration.fr.md")]
    public void Reference_WhenComparedWithTheShippedFile_DescribesEachSettingWithItsDefault(string page)
    {
        using var shipped = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionDirectory.Path, "src", "Tidhold.Sync", "tidhold-sync.json")));
        var expected = shipped.RootElement.GetProperty("TidholdSync").EnumerateObject().Select(setting => (setting.Name, setting.Value.ValueKind == JsonValueKind.String ? setting.Value.GetString() ?? string.Empty : setting.Value.GetRawText()));

        var described = Row().Matches(File.ReadAllText(Path.Combine(SolutionDirectory.Path, "docs", page)))
            .Select(row => (row.Groups["name"].Value, row.Groups["default"].Value.Replace("\\|", "|", StringComparison.Ordinal)));

        described.Should().BeEquivalentTo(expected);
    }

    [GeneratedRegex(@"^\| `(?<name>\w+)` \| (`(?<default>[^`]*)`|empty|vide) \|", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Row();
}
