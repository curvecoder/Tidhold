using AwesomeAssertions;
using Microsoft.Data.Sqlite;

namespace Tidhold.Ctl.Tests;

/// <summary>
/// The part of a restore that runs as the service account once the server is stopped: database, keys and files put back,
/// what they replace kept aside (ADR 0050).
/// </summary>
public sealed class BackupRestorerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Restore_WhenAFileWasDeletedSinceTheCopy_BringsItBack()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        File.Delete(Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg"));

        var restored = await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        restored.Should().BeTrue(fixture.Output.ToString());
        (await File.ReadAllTextAsync(Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg"), Token)).Should().Be("sand and sea");
    }

    [Fact]
    public async Task Restore_WhenTheDatabaseCannotTakeItsPlace_LeavesThePreviousOne()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        fixture.Execute("CREATE TABLE Later (Id INTEGER)");
        var before = await File.ReadAllBytesAsync(fixture.DatabaseFile, Token);
        using var interruption = new CancellationTokenSource();
        await interruption.CancelAsync();

        var restore = () => fixture.Restorer.RestoreAsync(copy, force: false, interruption.Token);

        await restore.Should().ThrowAsync<OperationCanceledException>();
        (await File.ReadAllBytesAsync(fixture.DatabaseFile, Token)).Should().Equal(before);
        Directory.EnumerateFiles(fixture.Data, "*.restoring").Should().BeEmpty();
    }

    [Fact]
    public async Task Restore_WhenAFileOfTheCopyCannotBeRead_KeepsTheOneInPlaceAndTellsItStoppedHalfWay()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        var inPlace = Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg");
        await File.WriteAllTextAsync(inPlace, "changed since", Token);
        var copied = Path.Combine(fixture.CopyFolder(copy), "files", BackupFixture.PhotosLocation.ToString(), "ben", "beach.jpg");
        await using var locked = new FileStream(copied, FileMode.Open, FileAccess.Read, FileShare.None);

        var restored = await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        restored.Should().BeFalse();
        fixture.Restorer.StoppedHalfWay.Should().BeTrue();
        (await File.ReadAllTextAsync(inPlace, Token)).Should().Be("changed since");
        Directory.EnumerateFiles(fixture.PhotosRoot, "*.restoring", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task Restore_WhenRunAgainInTheSameSecond_KeepsWhatEachReplacedApart()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        var restored = await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        restored.Should().BeTrue(fixture.Output.ToString());
        Directory.EnumerateDirectories(fixture.Data, ".tidhold-replaced-*").Should().HaveCount(2);
    }

    [Fact]
    public async Task Restore_WhenAStorageLocationAlreadyHasThatFolder_TakesAnotherName()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        await fixture.Restorer.RestoreAsync(copy, force: false, Token);
        var first = Directory.EnumerateDirectories(fixture.Data, ".tidhold-replaced-*").Single();
        Directory.CreateDirectory(Path.Combine(fixture.PhotosRoot, Path.GetFileName(first)));
        Directory.Delete(first, recursive: true);

        await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        Directory.EnumerateDirectories(fixture.Data, ".tidhold-replaced-*").Should().ContainSingle().Which.Should().NotBe(first);
    }

    [Fact]
    public async Task Restore_WhenTheBackupDiskIsReadOnly_RestoresFromIt()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        File.Delete(Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg"));
        var lockFile = Path.Combine(fixture.Destination, ".lock");
        File.SetAttributes(lockFile, FileAttributes.ReadOnly);
        try
        {
            var restored = await fixture.Restorer.RestoreAsync(copy, force: false, Token);

            restored.Should().BeTrue(fixture.Output.ToString());
            (await File.ReadAllTextAsync(Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg"), Token)).Should().Be("sand and sea");
        }
        finally
        {
            File.SetAttributes(lockFile, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task Restore_WhenFilesChangedOrAppearedSinceTheCopy_PutsTheCopiedOnesBackAndKeepsTheOthersAside()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        await File.WriteAllTextAsync(Path.Combine(fixture.DefaultRoot, "ana", "notes.txt"), "a later list", Token);
        BackupFixture.Write(Path.Combine(fixture.DefaultRoot, "ana", "trips", "new", "plan.txt"), "added later");

        await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        (await File.ReadAllTextAsync(Path.Combine(fixture.DefaultRoot, "ana", "notes.txt"), Token)).Should().Be("shopping list");
        Directory.Exists(Path.Combine(fixture.DefaultRoot, "ana", "trips", "new")).Should().BeFalse();
        var aside = Directory.EnumerateDirectories(fixture.DefaultRoot, ".tidhold-replaced-*").Should().ContainSingle().Which;
        (await File.ReadAllTextAsync(Path.Combine(aside, "ana", "notes.txt"), Token)).Should().Be("a later list");
        (await File.ReadAllTextAsync(Path.Combine(aside, "ana", "trips", "new", "plan.txt"), Token)).Should().Be("added later");
        File.Exists(Path.Combine(aside, "ana", "trips", "map.txt")).Should().BeFalse("an unchanged file stays where it is");
    }

    [Fact]
    public async Task Restore_WhenTheDatabaseChangedSinceTheCopy_PutsTheCopiedOneBackAndKeepsTheReplacedOneAside()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        fixture.Execute("INSERT INTO Notes VALUES ('after the copy')");

        await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        Notes(fixture.DatabaseFile).Should().Equal("before the copy");
        var aside = Directory.EnumerateDirectories(fixture.Data, ".tidhold-replaced-*").Should().ContainSingle().Which;
        Notes(Path.Combine(aside, "tidhold.db")).Should().Equal("before the copy", "after the copy");
    }

    [Fact]
    public async Task Restore_WhenTheKeysChangedSinceTheCopy_PutsTheCopiedKeysBack()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        File.Delete(Path.Combine(fixture.Data, "keys", "key-1.xml"));
        BackupFixture.Write(Path.Combine(fixture.Data, "keys", "key-2.xml"), "<other />");

        await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        Directory.EnumerateFiles(Path.Combine(fixture.Data, "keys")).Select(Path.GetFileName).Should().Equal("key-1.xml");
    }

    [Fact]
    public async Task Restore_WhenTheCopyFailedItsCheck_RefusesAndChangesNothing()
    {
        using var fixture = new BackupFixture();
        fixture.DamageTheNextCopy(await fixture.BackUpAsync());
        await fixture.Writer.WriteAsync(Token);
        var failed = fixture.Catalog.List()[0].Name;
        File.Delete(Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg"));

        var restored = await fixture.Restorer.RestoreAsync(failed, force: false, Token);

        restored.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("--force");
        File.Exists(Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg")).Should().BeFalse();
    }

    [Fact]
    public async Task Restore_WhenACopyThatFailedItsCheckIsForced_PutsItBack()
    {
        using var fixture = new BackupFixture();
        fixture.DamageTheNextCopy(await fixture.BackUpAsync());
        await fixture.Writer.WriteAsync(Token);
        var failed = fixture.Catalog.List()[0].Name;
        File.Delete(Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg"));

        var restored = await fixture.Restorer.RestoreAsync(failed, force: true, Token);

        restored.Should().BeTrue(fixture.Output.ToString());
        File.Exists(Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg")).Should().BeTrue();
    }

    [Fact]
    public async Task Restore_WhenALocationOfTheCopiedDatabaseIsNotAFullPath_RefusesAndChangesNothing()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        Run(Path.Combine(fixture.CopyFolder(copy), "database", "tidhold.db"), "UPDATE StorageLocations SET RootPath = 'photos' WHERE Name = 'Photos'");
        File.Delete(Path.Combine(fixture.DefaultRoot, "ana", "notes.txt"));

        var restored = await fixture.Restorer.RestoreAsync(copy, force: true, Token);

        restored.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("Photos");
        File.Exists(Path.Combine(fixture.DefaultRoot, "ana", "notes.txt")).Should().BeFalse();
    }

    [Theory]
    [InlineData("data")]
    [InlineData("parent of the data")]
    [InlineData("keys")]
    [InlineData("destination")]
    public async Task Restore_WhenALocationOverlapsTheDataFolder_RefusesAndChangesNothing(string place)
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        var root = place switch
        {
            "data" => fixture.Data,
            "parent of the data" => fixture.Root,
            "keys" => Path.Combine(fixture.Data, "keys"),
            _ => fixture.Destination,
        };
        Run(Path.Combine(fixture.CopyFolder(copy), "database", "tidhold.db"), $"UPDATE StorageLocations SET RootPath = '{root.Replace("'", "''", StringComparison.Ordinal)}' WHERE Name = 'Photos'");
        File.Delete(Path.Combine(fixture.DefaultRoot, "ana", "notes.txt"));

        var restored = await fixture.Restorer.RestoreAsync(copy, force: true, Token);

        restored.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("Photos").And.Contain("Nothing was changed.");
        File.Exists(Path.Combine(fixture.DefaultRoot, "ana", "notes.txt")).Should().BeFalse();
        Directory.EnumerateDirectories(fixture.Data, ".tidhold-replaced-*").Should().BeEmpty();
    }

    [Fact]
    public async Task Restore_WhenALocationFolderIsMissing_RefusesAndNamesIt()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        Directory.Delete(fixture.PhotosRoot, recursive: true);

        var restored = await fixture.Restorer.RestoreAsync(copy, force: false, Token);

        restored.Should().BeFalse();
        fixture.Output.ToString().Should().Contain(fixture.PhotosRoot);
    }

    [Fact]
    public async Task Restore_WhenTheDiskOfALocationIsNotMounted_RefusesUnlessForced()
    {
        using var fixture = new BackupFixture();
        fixture.MarkLocations();
        var copy = await fixture.BackUpAsync();
        Directory.Delete(fixture.PhotosRoot, recursive: true);
        Directory.CreateDirectory(fixture.PhotosRoot);

        var refused = await fixture.Restorer.RestoreAsync(copy, force: false, Token);
        var written = Directory.EnumerateFileSystemEntries(fixture.PhotosRoot).ToList();
        var forced = await fixture.Restorer.RestoreAsync(copy, force: true, Token);

        refused.Should().BeFalse();
        written.Should().BeEmpty();
        fixture.Output.ToString().Should().Contain("is not mounted");
        forced.Should().BeTrue(fixture.Output.ToString());
        File.Exists(BackupFixture.MarkerOf(fixture.PhotosRoot, BackupFixture.PhotosLocation)).Should().BeTrue("the copy holds the marker too");
    }

    [Fact]
    public async Task Backup_WhenTheDiskOfALocationIsNotMounted_FailsItsCheckAndKeepsTheOlderCopies()
    {
        using var fixture = new BackupFixture();
        fixture.MarkLocations();
        await fixture.BackUpAsync();
        Directory.Delete(fixture.PhotosRoot, recursive: true);
        Directory.CreateDirectory(fixture.PhotosRoot);

        var passed = await fixture.Writer.WriteAsync(Token);

        passed.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("is not mounted").And.Contain("No older copy was removed");
    }

    [Fact]
    public async Task Restore_WhenTheCopyDoesNotExist_Refuses()
    {
        using var fixture = new BackupFixture();

        var restored = await fixture.Restorer.RestoreAsync("20200101-000000", force: false, Token);

        restored.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("backup --list");
    }

    private static List<string> Notes(string database)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Text FROM Notes ORDER BY rowid";
        using var reader = command.ExecuteReader();
        var notes = new List<string>();
        while (reader.Read())
        {
            notes.Add(reader.GetString(0));
        }

        return notes;
    }

    private static void Run(string database, string statement)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = statement;
        command.ExecuteNonQuery();
    }
}
