using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl.Tests;

/// <summary>Scheduled backups: what a copy holds, links to the previous copy, rotation, check and status (ADR 0050).</summary>
public sealed class BackupWriterTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Write_WhenTheServerHasDataAndSettings_CopiesTheDatabaseFilesKeysAndSettings()
    {
        using var fixture = new BackupFixture();

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeTrue(fixture.Output.ToString());
        var copy = fixture.CopyFolder("20261223-033000");
        (await File.ReadAllTextAsync(Path.Combine(copy, "files", BackupFixture.DefaultLocation.ToString(), "ana", "trips", "map.txt"), Token)).Should().Be("north");
        (await File.ReadAllTextAsync(Path.Combine(copy, "files", BackupFixture.PhotosLocation.ToString(), "ben", "beach.jpg"), Token)).Should().Be("sand and sea");
        (await File.ReadAllTextAsync(Path.Combine(copy, "keys", "key-1.xml"), Token)).Should().Be("<key />");
        (await File.ReadAllTextAsync(Path.Combine(copy, "settings", SettingsFolderInCopy(fixture), "tidhold.json"), Token)).Should().Be("{}");
        Directory.Exists(Path.Combine(copy, "files", BackupFixture.DefaultLocation.ToString(), "..", "..", "cache")).Should().BeFalse();
        NotesIn(Path.Combine(copy, "database", "tidhold.db")).Should().Equal("before the copy");
    }

    [Fact]
    public async Task Write_WhenTheCopyIsComplete_RecordsAPassedCheckInItsManifest()
    {
        using var fixture = new BackupFixture();

        await fixture.Writer.WriteAsync(Token);

        var manifest = fixture.Catalog.Find("20261223-033000")?.Manifest;
        manifest.Should().NotBeNull();
        manifest.Check.Passed.Should().BeTrue(string.Join(" ", manifest.Check.Problems));
        manifest.Check.DatabaseIntegrity.Should().Be("ok");
        manifest.Check.SampledFiles.Should().Be(5, "three user files, one key and one settings file are all within the sample size");
        manifest.Locations.Select(location => location.Name).Should().Equal("Data disk", "Photos");
        manifest.Totals.Files.Should().Be(5);
    }

    [Fact]
    public async Task Write_WhenAFileIsUnchangedSinceThePreviousCopy_LinksItAndCopiesOnlyTheChangedOnes()
    {
        using var fixture = new BackupFixture();
        var first = await fixture.BackUpAsync();
        var changed = Path.Combine(fixture.PhotosRoot, "ben", "beach.jpg");
        await File.WriteAllTextAsync(changed, "sand, sea and a boat", Token);
        File.SetLastWriteTimeUtc(changed, File.GetLastWriteTimeUtc(changed).AddMinutes(5));
        fixture.Linker.Links.Clear();

        var second = await fixture.BackUpAsync();

        var linked = fixture.Linker.Links.Select(link => Path.GetRelativePath(fixture.CopyFolder(first), link.Existing).Replace('\\', '/')).ToList();
        linked.Should().HaveCount(4).And.NotContain(path => path.EndsWith("beach.jpg", StringComparison.Ordinal));
        (await File.ReadAllTextAsync(Path.Combine(fixture.CopyFolder(second), "files", BackupFixture.PhotosLocation.ToString(), "ben", "beach.jpg"), Token)).Should().Be("sand, sea and a boat");
        (await File.ReadAllTextAsync(Path.Combine(fixture.CopyFolder(first), "files", BackupFixture.PhotosLocation.ToString(), "ben", "beach.jpg"), Token)).Should().Be("sand and sea");
        var totals = fixture.Catalog.Find(second)?.Manifest?.Totals;
        totals.Should().Be(new BackupTotals(Files: 5, Bytes: totals?.Bytes ?? 0, CopiedFiles: 1, CopiedBytes: 20, LinkedFiles: 4, SkippedLinks: 0));
    }

    [Fact]
    public async Task Write_WhenMoreCopiesThanCopiesToKeepExist_RemovesTheOldestAfterTheNewCopy()
    {
        using var fixture = new BackupFixture(copiesToKeep: 2);
        var first = await fixture.BackUpAsync();
        var second = await fixture.BackUpAsync();

        var third = await fixture.BackUpAsync();

        fixture.Catalog.List().Select(copy => copy.Name).Should().Equal(third, second);
        Directory.Exists(fixture.CopyFolder(first)).Should().BeFalse();
    }

    [Fact]
    public async Task Write_WhenAFileIsDeletedDuringTheBackup_LeavesItOutAndPasses()
    {
        using var fixture = new BackupFixture();
        await fixture.BackUpAsync();
        fixture.Linker.Before = existing =>
        {
            if (existing.EndsWith("map.txt", StringComparison.Ordinal))
            {
                File.Delete(Path.Combine(fixture.DefaultRoot, "ana", "trips", "map.txt"));
                return false;
            }

            return true;
        };

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeTrue("people go on using the server while it is copied: " + fixture.Output);
        var copy = fixture.Catalog.List()[0];
        Directory.GetFiles(copy.Path, "map.txt", SearchOption.AllDirectories).Should().BeEmpty();
    }

    [Fact]
    public async Task Write_WhenTheDiskOfALocationGoesAwayDuringTheCopy_FailsTheCheck()
    {
        using var fixture = new BackupFixture();
        fixture.MarkLocations();
        await fixture.BackUpAsync();
        fixture.Linker.Before = existing =>
        {
            if (existing.EndsWith("notes.txt", StringComparison.Ordinal))
            {
                File.Delete(BackupFixture.MarkerOf(fixture.DefaultRoot, BackupFixture.DefaultLocation));
                File.Delete(Path.Combine(fixture.DefaultRoot, "ana", "trips", "map.txt"));
            }

            return true;
        };

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeFalse("what the copy lacks was not deleted by anyone");
        fixture.Output.ToString().Should().Contain("went away");
    }

    [Fact]
    public async Task Write_WhenAFileOfThePreviousCopyWasDamagedOnItsDisk_CopiesItAgain()
    {
        using var fixture = new BackupFixture();
        await fixture.BackUpAsync();
        fixture.Linker.Corruption = "damaged";

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeTrue(fixture.Output.ToString());
        fixture.Output.ToString().Should().Contain("copied again");
        var copy = fixture.Catalog.List()[0];
        var map = Directory.GetFiles(copy.Path, "map.txt", SearchOption.AllDirectories).Should().ContainSingle().Which;
        (await File.ReadAllTextAsync(map, Token)).Should().Be("north");
    }

    [Fact]
    public async Task Write_WhenACopiedFileDiffersFromItsSource_FailsTheCheckAndRemovesNoOlderCopy()
    {
        using var fixture = new BackupFixture(copiesToKeep: 1);
        var first = await fixture.BackUpAsync();
        fixture.DamageTheNextCopy(first);

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeFalse();
        Directory.Exists(fixture.CopyFolder(first)).Should().BeTrue("a copy that failed its check never replaces a good one");
        var failed = fixture.Catalog.List()[0];
        failed.Name.Should().NotBe(first);
        failed.Passed.Should().BeFalse();
        (failed.Manifest?.Check.Problems ?? []).Should().Contain(problem => problem.Contains("differs from its source", StringComparison.Ordinal));
        var status = Status(fixture);
        status.GetProperty("result").GetString().Should().Be("check-failed");
        status.GetProperty("problems").GetInt32().Should().Be((failed.Manifest?.Check.Problems ?? []).Count).And.BePositive();
    }

    [Fact]
    public async Task Write_WhenTheCopySucceeds_LeavesAStatusTheServerReads()
    {
        using var fixture = new BackupFixture();

        await fixture.Writer.WriteAsync(Token);

        var status = Status(fixture);
        status.GetProperty("result").GetString().Should().Be("succeeded");
        status.GetProperty("copy").GetString().Should().Be("20261223-033000");
        status.GetProperty("destination").GetString().Should().Be(fixture.Destination);
        status.GetProperty("sizeBytes").GetInt64().Should().BePositive();
        status.GetProperty("lastSuccessAt").GetDateTimeOffset().Should().Be(fixture.Clock.GetUtcNow());
        status.GetProperty("problems").GetInt32().Should().Be(0);
    }

    [Fact]
    public async Task Write_WhenTheDestinationDiskIsMissing_RecordsAFailureAndKeepsTheLastSuccess()
    {
        using var fixture = new BackupFixture();
        await fixture.BackUpAsync();
        var lastSuccess = fixture.Clock.GetUtcNow().AddDays(-1);
        Directory.Move(fixture.Destination, fixture.Destination + "-unplugged");

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeFalse();
        var status = Status(fixture);
        status.GetProperty("result").GetString().Should().Be("failed");
        status.GetProperty("problem").GetString().Should().Contain(fixture.Destination);
        status.GetProperty("lastSuccessAt").GetDateTimeOffset().Should().Be(lastSuccess);
        status.GetProperty("problems").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task Write_WhenAnotherBackupHoldsTheDestination_SaysSoAndCopiesNothing()
    {
        using var fixture = new BackupFixture();
        Directory.CreateDirectory(fixture.Destination);
        using var other = new FileStream(Path.Combine(fixture.Destination, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("Another backup or restore is using");
        Directory.EnumerateDirectories(fixture.Destination).Should().BeEmpty();
    }

    [Fact]
    public async Task Write_WhenTheDestinationCannotBeWritten_RecordsThatRatherThanABusyDestination()
    {
        using var fixture = new BackupFixture();
        Directory.CreateDirectory(fixture.Destination);
        var lockFile = Path.Combine(fixture.Destination, ".lock");
        await File.WriteAllTextAsync(lockFile, string.Empty, Token);
        File.SetAttributes(lockFile, FileAttributes.ReadOnly);
        try
        {
            var written = await fixture.Writer.WriteAsync(Token);

            written.Should().BeFalse();
            fixture.Output.ToString().Should().NotContain("Another backup");
            Status(fixture).GetProperty("problem").GetString().Should().Contain("cannot write in " + fixture.Destination);
        }
        finally
        {
            File.SetAttributes(lockFile, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task Write_WhenTheDestinationIsInsideAStorageLocation_RefusesToCopyItIntoItself()
    {
        using var fixture = new BackupFixture();
        var destination = Path.Combine(fixture.PhotosRoot, "backups");
        Directory.CreateDirectory(destination);
        var writer = new BackupWriter(
            Microsoft.Extensions.Options.Options.Create(new BackupsOptions { Destination = destination, CopiesToKeep = 3, CheckSampleSize = 5, KeysDirectory = fixture.Backups.Value.KeysDirectory }),
            fixture.Releases,
            new BackupCatalog(Microsoft.Extensions.Options.Options.Create(new BackupsOptions { Destination = destination }), fixture.Output),
            fixture.Layout,
            new TreeCopier(fixture.Linker),
            fixture.Status,
            fixture.Output,
            fixture.Clock);

        var written = await writer.WriteAsync(Token);

        written.Should().BeFalse();
        Status(fixture).GetProperty("problem").GetString().Should().Contain("Photos");
        Directory.EnumerateDirectories(destination).Should().BeEmpty();
    }

    // The server accepts such a location: a copy that leaves it out must not look like a good one.
    [Fact]
    public async Task Write_WhenAStorageLocationIsItselfALink_CopiesWhatItLeadsTo()
    {
        using var fixture = new BackupFixture();
        var real = fixture.PhotosRoot + "-disk";
        Directory.Move(fixture.PhotosRoot, real);
        try
        {
            FolderLink.Create(fixture.PhotosRoot, real);
        }
        catch (InvalidOperationException)
        {
            // A system that cannot create folder links cannot have one in the data either.
            return;
        }

        await fixture.Writer.WriteAsync(Token);

        File.Exists(Path.Combine(fixture.CopyFolder("20261223-033000"), "files", BackupFixture.PhotosLocation.ToString(), "ben", "beach.jpg")).Should().BeTrue();
    }

    [Fact]
    public async Task Write_WhenAStorageLocationHoldsALink_SkipsItWithoutFollowingIt()
    {
        using var fixture = new BackupFixture();
        var outside = Path.Combine(fixture.Root, "outside");
        BackupFixture.Write(Path.Combine(outside, "secret.txt"), "not for the copy");
        try
        {
            FolderLink.Create(Path.Combine(fixture.PhotosRoot, "ben", "elsewhere"), outside);
        }
        catch (InvalidOperationException)
        {
            // A system that cannot create folder links cannot have one in the data either.
            return;
        }

        await fixture.Writer.WriteAsync(Token);

        var copy = fixture.CopyFolder("20261223-033000");
        Directory.Exists(Path.Combine(copy, "files", BackupFixture.PhotosLocation.ToString(), "ben", "elsewhere")).Should().BeFalse();
        (fixture.Catalog.Find("20261223-033000")?.Manifest?.Totals.SkippedLinks ?? -1).Should().Be(1);
    }

    [Fact]
    public async Task Write_WhenNoDestinationIsSet_SaysHowToSetOneAndCopiesNothing()
    {
        using var fixture = new BackupFixture(destination: string.Empty);

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("Tidhold:Backups:Destination");
        Directory.EnumerateFileSystemEntries(fixture.Destination).Should().BeEmpty();
    }

    [Fact]
    public async Task List_WhenCopiesExist_ShowsEachWithItsDateSizeAndCheck()
    {
        using var fixture = new BackupFixture();
        var first = await fixture.BackUpAsync();
        var second = await fixture.BackUpAsync();

        await fixture.Catalog.ListAsync(Token);

        var lines = fixture.Output.ToString().Split('\n');
        lines.Should().Contain(line => line.StartsWith(second, StringComparison.Ordinal) && line.Contains("2026-12-24 03:30", StringComparison.Ordinal) && line.Contains("check passed", StringComparison.Ordinal));
        lines.Should().Contain(line => line.StartsWith(first, StringComparison.Ordinal) && line.Contains(" B", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"check":null}""")]
    [InlineData("""{"format":1,"databaseFile":"tidhold.db","keysDirectory":"keys","locations":[null],"settingsPaths":[],"totals":{},"check":{"databaseIntegrity":"ok","problems":[]}}""")]
    public async Task ListAsync_WhenTheManifestLacksAPart_ListsTheCopyWithoutManifest(string content)
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        await File.WriteAllTextAsync(Path.Combine(fixture.CopyFolder(copy), "manifest.json"), content, Token);

        await fixture.Catalog.ListAsync(Token);

        fixture.Catalog.Find(copy).Should().BeOfType<BackupCopy>().Which.Manifest.Should().BeNull("a manifest the service account may have written is read with care");
        fixture.Output.ToString().Should().Contain(copy);
    }

    [Fact]
    public async Task Find_WhenTheManifestIsALinkToAFileOverTheLimit_GivesACopyWithoutManifest()
    {
        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        var manifest = Path.Combine(fixture.CopyFolder(copy), "manifest.json");
        var large = Path.Combine(fixture.Root, "large.json");
        await File.WriteAllBytesAsync(large, new byte[BackupManifest.MaximumBytes + 1], Token);
        File.Delete(manifest);
        if (!NoFollowFileTests.TryLink(manifest, large))
        {
            return;
        }

        var found = fixture.Catalog.Find(copy);

        found.Should().BeOfType<BackupCopy>().Which.Manifest.Should().BeNull();
    }

    [Fact]
    public async Task Find_WhenTheManifestIsAPipe_GivesACopyWithoutManifestWithoutWaiting()
    {
        if (!OperatingSystem.IsLinux())
        {
            // Only Linux runs tidholdctl as root, and only there can the service account make a named pipe.
            return;
        }

        using var fixture = new BackupFixture();
        var copy = await fixture.BackUpAsync();
        var manifest = Path.Combine(fixture.CopyFolder(copy), "manifest.json");
        File.Delete(manifest);
        await NoFollowFileTests.MakePipeAsync(manifest);

        var finding = Task.Run(() => fixture.Catalog.Find(copy), Token);
        var finished = await Task.WhenAny(finding, Task.Delay(TimeSpan.FromSeconds(10), Token));

        finished.Should().BeSameAs(finding, "a pipe in place of the manifest must not make root wait");
        (await finding).Should().BeOfType<BackupCopy>().Which.Manifest.Should().BeNull();
    }

    [Theory]
    [InlineData("../data")]
    [InlineData("20261223-033000/../..")]
    [InlineData("latest")]
    public void Find_WhenTheNameIsNotACopyName_FindsNothing(string name)
    {
        using var fixture = new BackupFixture();

        fixture.Catalog.Find(name).Should().BeNull();
    }

    private static string SettingsFolderInCopy(BackupFixture fixture) => BackupLayout.SettingsFolderOf(fixture.Settings);

    private static JsonElement Status(BackupFixture fixture)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(fixture.StatusFile));
        return document.RootElement.Clone();
    }

    private static List<string> NotesIn(string database)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = database, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Text FROM Notes";
        using var reader = command.ExecuteReader();
        var notes = new List<string>();
        while (reader.Read())
        {
            notes.Add(reader.GetString(0));
        }

        return notes;
    }

    [Fact]
    public async Task Write_WhenARestoreStoppedHalfWay_CopiesNothingAndKeepsEveryCopy()
    {
        using var fixture = new BackupFixture(copiesToKeep: 1);
        var good = await fixture.BackUpAsync();
        fixture.Clock.Advance(TimeSpan.FromDays(1));
        Directory.CreateDirectory(fixture.Layout.Root);
        fixture.Layout.NoteRestore(isUnfinished: true);

        var written = await fixture.Writer.WriteAsync(Token);

        written.Should().BeFalse();
        Directory.EnumerateDirectories(fixture.Destination).Select(Path.GetFileName).Should().Equal(good);
        Status(fixture).GetProperty("problem").GetString().Should().Contain("restore");
    }
}
