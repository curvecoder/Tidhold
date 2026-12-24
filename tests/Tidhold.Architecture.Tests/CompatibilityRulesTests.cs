using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;

namespace Tidhold.Architecture.Tests;

/// <summary>
/// What an installed server already holds cannot be broken by an update (ADR 0054): a published database migration stays
/// as it was, and a published setting keeps its name. The lists in <c>compatibility/</c> record both.
/// </summary>
public sealed class CompatibilityRulesTests
{
    private static readonly string MigrationsFolder = Path.Combine(SolutionDirectory.Path, "src", "Tidhold.Server", "Data", "Migrations");
    private static readonly string MigrationsList = Path.Combine(SolutionDirectory.Path, "compatibility", "migrations.txt");
    private static readonly string SettingsList = Path.Combine(SolutionDirectory.Path, "compatibility", "settings.txt");

    [Fact]
    public void Migrations_WhenComparedWithTheList_AreEachRecordedWithTheirFingerprint()
    {
        var recorded = ReadLines(MigrationsList).ToHashSet(StringComparer.Ordinal);

        var missing = CurrentMigrations().Where(line => !recorded.Contains(line)).ToList();

        missing.Should().BeEmpty(
            "every migration is recorded in compatibility/migrations.txt once written, and a recorded one never changes: "
            + "a server that applied it would not apply it again. Add a new migration instead, or add these lines for a new one");
    }

    [Fact]
    public void Migrations_WhenRecorded_StillExist()
    {
        var current = CurrentMigrations().Select(line => line.Split(' ')[0]).ToHashSet(StringComparer.Ordinal);

        var removed = ReadLines(MigrationsList).Select(line => line.Split(' ')[0]).Where(name => !current.Contains(name)).ToList();

        removed.Should().BeEmpty("a server that applied a migration keeps it in its history, so the migration must stay");
    }

    [Fact]
    public void Settings_WhenRecorded_AreStillDeclared()
    {
        var declared = ConfigurationRulesTests.EnumerateSettingKeys().ToHashSet(StringComparer.Ordinal);

        var removed = ReadLines(SettingsList).Where(key => !declared.Contains(key)).ToList();

        removed.Should().BeEmpty("the settings files of installed servers name these settings: renaming one would drop the administrator's value");
    }

    [Fact]
    public void Settings_WhenDeclared_AreRecorded()
    {
        var recorded = ReadLines(SettingsList).ToHashSet(StringComparer.Ordinal);

        var missing = ConfigurationRulesTests.EnumerateSettingKeys().Where(key => !recorded.Contains(key)).ToList();

        missing.Should().BeEmpty("every setting is recorded in compatibility/settings.txt, so that its name is kept from then on");
    }

    // One line per migration: its name and the SHA-256 of the migration and its designer file, with LF line ends so that the
    // checkout of Windows and of Linux give the same fingerprint.
    private static IEnumerable<string> CurrentMigrations() =>
        Directory.EnumerateFiles(MigrationsFolder, "*.cs")
            .Where(file => !file.EndsWith(".Designer.cs", StringComparison.Ordinal) && !file.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(file =>
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var text = Normalized(file) + Normalized(Path.Combine(MigrationsFolder, name + ".Designer.cs"));
                return $"{name} {Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))}";
            });

    private static string Normalized(string file) => File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal);

    private static IEnumerable<string> ReadLines(string file) =>
        File.Exists(file)
            ? File.ReadLines(file).Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#'))
            : [];
}
