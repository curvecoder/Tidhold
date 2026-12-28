using System.Net;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

public sealed class DatabaseStartupTests : IDisposable
{
    private readonly string _dataDirectory = Directory.CreateTempSubdirectory("tidhold-db-").FullName;

    private string DatabasePath => Path.Combine(_dataDirectory, "tidhold.db");

    private string BackupDirectory => Path.Combine(_dataDirectory, "backups");

    [Fact]
    public async Task Start_WhenDatabaseDoesNotExist_CreatesItWithEveryMigrationApplied()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await using var scope = factory.Services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        var pending = await context.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken);
        var applied = await context.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken);

        File.Exists(DatabasePath).Should().BeTrue();
        pending.Should().BeEmpty();
        applied.Should().NotBeEmpty();
    }

    [Fact]
    public void Start_WhenDatabaseDoesNotExist_WritesNoBackup()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        ListBackups().Should().BeEmpty();
    }

    [Fact]
    public void Start_WhenExistingDatabaseHasPendingMigrations_BacksItUpBeforeMigrating()
    {
        CreateDatabaseWithMarkerTable(DatabasePath);

        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var backup = ListBackups().Should().ContainSingle().Subject;
        TableNames(backup).Should().Contain("marker").And.NotContain("__EFMigrationsHistory");
        TableNames(DatabasePath).Should().Contain("marker").And.Contain("__EFMigrationsHistory");
    }

    [Fact]
    public void Start_WhenNoMigrationIsPending_WritesNoBackup()
    {
        using (var first = CreateFactory())
        {
            first.CreateClient().Dispose();
        }

        using var second = CreateFactory();
        using var client = second.CreateClient();

        ListBackups().Should().BeEmpty();
    }

    [Fact]
    public void Start_WhenBackupsExceedTheLimit_DeletesTheOldest()
    {
        Directory.CreateDirectory(BackupDirectory);
        string[] old = ["tidhold-20200101-000000-000.db", "tidhold-20210101-000000-000.db", "tidhold-20220101-000000-000.db"];
        foreach (var name in old)
        {
            File.WriteAllText(Path.Combine(BackupDirectory, name), "old backup");
        }

        CreateDatabaseWithMarkerTable(DatabasePath);

        using var factory = CreateFactory(("Tidhold:Database:BackupsToKeep", "2"));
        using var client = factory.CreateClient();

        var kept = ListBackups().Select(Path.GetFileName).ToArray();
        kept.Should().HaveCount(2).And.Contain("tidhold-20220101-000000-000.db");
        kept.Should().NotContain(old[0]).And.NotContain(old[1]);
    }

    [Fact]
    public void Start_WhenTheUpdateOfTheDatabaseFailsAgainAndAgain_KeepsTheCopyMadeBeforeTheFirstAttempt()
    {
        // A table of the schema already there makes the first migration fail, at each start.
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE AspNetUsers (Id INTEGER PRIMARY KEY);";
            command.ExecuteNonQuery();
        }

        var first = string.Empty;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            using var factory = CreateFactory(("Tidhold:Database:BackupsToKeep", "2"));
            var start = () => factory.CreateClient();
            start.Should().Throw<InvalidOperationException>();
            first = first.Length == 0 ? ListBackups().Should().ContainSingle().Which : first;
        }

        ListBackups().Should().Contain(first, "it is the one to return to").And.HaveCountLessThanOrEqualTo(3, "a server that starts again every five seconds must not fill the disk");
    }

    [Fact]
    public void Start_WhenTheUpdateSucceedsAfterManyFailures_StillKeepsTheCopyToReturnTo()
    {
        Run("CREATE TABLE AspNetUsers (Id INTEGER PRIMARY KEY);");
        var first = string.Empty;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            using var failing = CreateFactory(("Tidhold:Database:BackupsToKeep", "2"));
            var start = () => failing.CreateClient();
            start.Should().Throw<InvalidOperationException>();
            first = first.Length == 0 ? ListBackups().Should().ContainSingle().Which : first;
        }

        Run("DROP TABLE AspNetUsers;");
        using var factory = CreateFactory(("Tidhold:Database:BackupsToKeep", "2"));
        using var client = factory.CreateClient();

        ListBackups().Should().Contain(first, "the administrator may return to the previous version after the update").And.HaveCount(2);

        void Run(string statement)
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = statement;
            command.ExecuteNonQuery();
        }
    }

    [Fact]
    public void Start_WhenBackupDirectoryIsSet_WritesBackupThere()
    {
        var elsewhere = Path.Combine(_dataDirectory, "elsewhere");
        CreateDatabaseWithMarkerTable(DatabasePath);

        using var factory = CreateFactory(("Tidhold:Database:BackupDirectory", elsewhere));
        using var client = factory.CreateClient();

        Directory.GetFiles(elsewhere, "tidhold-*.db").Should().ContainSingle();
    }

    [Fact]
    public void Start_WhenFileNameIsSet_UsesThatFile()
    {
        using var factory = CreateFactory(("Tidhold:Database:FileName", "other.db"));
        using var client = factory.CreateClient();

        File.Exists(Path.Combine(_dataDirectory, "other.db")).Should().BeTrue();
        File.Exists(DatabasePath).Should().BeFalse();
    }

    [Fact]
    public async Task Ready_WhenDatabaseFileIsMissing_ReportsUnhealthy()
    {
        await using var factory = CreateFactory(("Tidhold:Health:CacheDuration", "00:00:00"));
        using var client = factory.CreateClient();
        SqliteConnection.ClearAllPools();
        File.Delete(DatabasePath);

        using var response = await client.GetAsync(new Uri("/health/ready", UriKind.Relative), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        File.Exists(DatabasePath).Should().BeFalse("the health check must not create an empty database in place of the missing one");
    }

    [Theory]
    [InlineData("Tidhold:Database:BackupsToKeep", "0")]
    [InlineData("Tidhold:Database:FileName", "")]
    [InlineData("Tidhold:Database:FileName", "sub/tidhold.db")]
    [InlineData("Tidhold:Database:FileName", "..")]
    [InlineData("Tidhold:Trash:PurgeInterval", "60")]
    [InlineData("Tidhold:Notifications:CheckInterval", "25.00:00:00")]
    public void Start_WhenASettingIsInvalid_FailsWithMessageNamingTheSetting(string key, string value)
    {
        using var factory = CreateFactory((key, value));

        var start = () => factory.CreateClient();

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain(key);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_dataDirectory, recursive: true);
    }

    private TidholdServerFactory CreateFactory(params (string Key, string Value)[] settings)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Storage:DataDirectory"] = _dataDirectory };
        foreach (var (key, value) in settings)
        {
            all[key] = value;
        }

        return new TidholdServerFactory(all);
    }

    private string[] ListBackups() =>
        Directory.Exists(BackupDirectory) ? Directory.GetFiles(BackupDirectory, "tidhold-*.db") : [];

    private static void CreateDatabaseWithMarkerTable(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE marker (id INTEGER PRIMARY KEY);";
        command.ExecuteNonQuery();
    }

    private static List<string> TableNames(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table';";
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
