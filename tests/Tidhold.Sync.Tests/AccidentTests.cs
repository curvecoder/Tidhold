using System.Globalization;
using AwesomeAssertions;
using Tidhold.Sync.Local;

namespace Tidhold.Sync.Tests;

/// <summary>Restored backups, absent disks, power cuts and wrong clocks: what looks like a deletion without being one.</summary>
public sealed class AccidentTests
{
    // Moved under the name of a conflict, what the user left out would no longer be recognised, and would be sent.
    [Fact]
    public async Task Round_WhenAFileTakesTheNameOfAFolderThatHoldsSomethingLeftOut_LeavesTheFolderAndTellsIt()
    {
        using var fixture = new EngineFixture();
        fixture.Folder.Excluded = ["projects/secret"];
        fixture.Write("projects/plan.txt", "plan");
        fixture.Write("projects/secret/key.txt", "private");
        await fixture.RunAsync();
        await fixture.RunAsync();
        fixture.Server.Entries.Remove("projects/plan.txt");
        fixture.Server.Entries.Remove("projects");
        fixture.Server.Put("projects", "a file");

        var result = await fixture.RunAsync();
        await fixture.RunAsync();

        result.Problems.Should().ContainSingle().Which.Path.Should().Be("projects");
        fixture.Server.Entries.Keys.Should().NotContain(path => path.Contains("key.txt"));
        File.Exists(fixture.PathOf("projects/secret/key.txt")).Should().BeTrue();
    }

    [Fact]
    public async Task Round_WhenABackupOlderThanItsUploadsWasRestored_SendsThemAgain()
    {
        using var fixture = new EngineFixture();
        await fixture.RunAsync();
        fixture.Write("a.txt", "one");
        await fixture.RunAsync();

        // The server knows the cursor, which is from before the upload, and has nothing to tell since.
        fixture.Server.Entries.Clear();
        fixture.Server.IsSilent = true;
        await fixture.RunAsync();

        fixture.Read().Should().ContainKey("a.txt");
        fixture.Server.Entries["a.txt"].Content.Should().Be("one");
    }

    [Fact]
    public async Task Round_WhenOnlyTheDiskOfTheServerWentBack_KeepsWhatTheComputerHas()
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, FullListingInterval = TimeSpan.Zero });
        fixture.Server.Entries["edited.txt"] = ("newest", "\"20-6\"");
        fixture.Server.Entries["new.txt"] = ("new", "\"21-3\"");
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Server.IsSilent = true;
        fixture.Server.Entries.Clear();
        fixture.Server.Entries["edited.txt"] = ("old", "\"10-3\"");
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Read().Values.Should().BeEquivalentTo("newest", "new", "old");
    }

    [Fact]
    public async Task Round_WhenTheDiskGoesAwayDuringADownload_AgreesOnNothingWrittenInItsPlace()
    {
        using var fixture = new EngineFixture();
        await fixture.RunAsync();
        fixture.Server.Put("a.txt", "one");
        fixture.Server.Put("b.txt", "two");
        var away = fixture.Root + ".away";
        fixture.Server.Meanwhile = () =>
        {
            Directory.Move(fixture.Root, away);
            Directory.CreateDirectory(fixture.Root);
        };
        var round = () => fixture.RunAsync();

        await round.Should().ThrowAsync<Exception>();
        Directory.Delete(fixture.Root, recursive: true);
        Directory.Move(away, fixture.Root);
        await fixture.RunAsync();

        fixture.Server.Entries.Should().ContainKeys("a.txt", "b.txt");
        fixture.Read().Should().ContainKeys("a.txt", "b.txt");
    }

    // A disk that goes away may lose what it was told last, while the program and its database go on.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Round_WhenTheDiskGoesAwayAndLosesItsLastWrites_KeepsWhatTheServerHas(bool isServerLostFirst)
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "old");
        await fixture.RunAsync();
        fixture.Server.Put("a.txt", "the newest");
        fixture.Server.Put("b.txt", "added");
        fixture.Server.Put("c.txt", "last");
        var away = fixture.Root + ".away";
        var (requests, mark) = (0, string.Empty);
        fixture.Server.Meanwhile = Interrupt;
        var round = () => fixture.RunAsync();

        await round.Should().ThrowAsync<Exception>();
        if (isServerLostFirst)
        {
            Directory.Move(fixture.Root, away);
            await round.Should().ThrowAsync<Exception>();
        }

        fixture.Server.Meanwhile = null;
        Directory.Move(away, fixture.Root);
        fixture.Folder.WriteMark(mark);
        fixture.Write("a.txt", "old");
        File.Delete(fixture.PathOf("b.txt"));
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Server.Entries["a.txt"].Content.Should().Be("the newest");
        fixture.Server.Entries.Should().ContainKey("b.txt");
        fixture.Read().Should().ContainKey("b.txt");

        void Interrupt()
        {
            if (++requests != 3)
            {
                fixture.Server.Meanwhile = Interrupt;
                return;
            }

            mark = fixture.Folder.ReadMark() ?? string.Empty;
            if (isServerLostFirst)
            {
                throw new Remote.ServerUnavailableException(Remote.ServerProblem.Unreachable, "The request failed.");
            }

            Directory.Move(fixture.Root, away);
        }
    }

    [Fact]
    public async Task Round_WhenTheFolderIsGoneAfterItsLastDownload_SaysSoRatherThanBlameTheFile()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "a");
        fixture.Server.Meanwhile = () => Directory.Delete(fixture.Root, recursive: true);

        var round = () => fixture.RunAsync();

        await round.Should().ThrowAsync<FolderUnavailableException>();
    }

    [Fact]
    public async Task Round_WhenAnotherDiskIsMountedBelow_LeavesItAlone()
    {
        using var fixture = new EngineFixture();
        fixture.Write("Photos/a.jpg", "one");
        fixture.Write("b.txt", "two");
        fixture.Mounts.Add(fixture.PathOf("Photos"));

        var result = await fixture.RunAsync();

        // Never sent, its files cannot look deleted on the day the disk is not there.
        fixture.Server.Entries.Keys.Should().Equal("b.txt");
        result.Problems.Should().ContainSingle().Which.Path.Should().Be("Photos");
    }

    [Fact]
    public async Task Round_AfterAStopThatWasACut_BringsBackRatherThanDelete()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "one");
        await fixture.RunAsync();
        File.Delete(fixture.PathOf("a.txt"));
        using var reopened = fixture.Reopen(isCut: true);

        await reopened.RunAsync();
        var afterCut = reopened.Read().ContainsKey("a.txt");
        File.Delete(reopened.PathOf("a.txt"));
        await reopened.RunAsync();

        afterCut.Should().BeTrue();
        fixture.Server.Entries.Should().BeEmpty("the user deleted it once the disk was known to be right");
    }

    [Fact]
    public async Task Round_WhenTheRestoredBackupKnowsOnlyTheFolder_SendsItsFileAgain()
    {
        using var fixture = new EngineFixture();
        await fixture.RunAsync();
        fixture.Write("f/a.txt", "one");
        await fixture.RunAsync();

        // The folder was made before the backup, the file after it.
        fixture.Server.Entries.Remove("f/a.txt");
        fixture.Server.Journal.Remove("f/a.txt");
        await fixture.RunAsync();

        fixture.Read().Should().ContainKey("f/a.txt");
        fixture.Server.Entries.Should().ContainKey("f/a.txt");
    }

    [Fact]
    public async Task Round_WhenTheJournalWasReadInTwoTimes_TakesNothingForARestoredBackup()
    {
        using var fixture = new EngineFixture();
        fixture.Server.IsExact = true;
        fixture.Server.Put("c.txt", "deleted elsewhere");
        await fixture.RunAsync();
        fixture.Write("a.txt", "one");
        fixture.Write("b.txt", "two");
        await fixture.RunAsync();
        fixture.Server.Entries.Remove("c.txt");
        fixture.Server.Put("a.txt", "one, edited elsewhere");
        fixture.Server.Journal.AddRange(["c.txt", "a.txt"]);

        // The first page tells of what this computer sent, and the second one is refused.
        fixture.Server.PageSize = 2;
        fixture.Server.Allowed = 1;
        var round = () => fixture.RunAsync();
        await round.Should().ThrowAsync<Remote.ServerUnavailableException>();
        fixture.Server.Allowed = int.MaxValue;
        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Equal("a.txt", "b.txt");
        fixture.Read().Values.Should().BeEquivalentTo("one, edited elsewhere", "two");
    }

    [Fact]
    public async Task Round_WhenAFolderItMadeIsNotInTheJournal_ComparesBeforeItTakesTheServerForRestored()
    {
        using var fixture = new EngineFixture();
        fixture.Server.IsExact = true;
        fixture.Server.Put("c.txt", "deleted elsewhere");
        await fixture.RunAsync();
        Directory.CreateDirectory(fixture.PathOf("f"));
        await fixture.RunAsync();

        // The folder was already on the disk of the server, without a word in the journal.
        fixture.Server.Journal.Clear();
        fixture.Server.Entries.Remove("c.txt");
        fixture.Server.Journal.Add("c.txt");
        fixture.Database.ApplyRemote([], [], "0");
        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Equal("f");
        fixture.Read().Should().BeEmpty();
    }

    [Fact]
    public async Task Round_WhenTheJournalTellsOfManyFolders_ListsThemInAFewRequests()
    {
        using var fixture = new EngineFixture();
        fixture.Server.IsExact = true;
        await fixture.RunAsync();
        foreach (var number in Enumerable.Range(0, 200))
        {
            fixture.Server.Put($"f{number}/g/a.txt", "one");
            fixture.Server.Journal.AddRange([$"f{number}", $"f{number}/g", $"f{number}/g/a.txt"]);
        }

        fixture.Server.Put("untold.txt", "the next full listing tells of it");
        fixture.Server.Allowed = 30;
        await fixture.RunAsync();

        fixture.Read().Should().HaveCount(200).And.ContainKey("f199/g/a.txt");
    }

    [Fact]
    public async Task Round_WhenItStarts_GivesUpTheUnfinishedUploadsOfFilesThatAreGone()
    {
        using var fixture = new EngineFixture();
        fixture.Write("there.txt", "one");

        await fixture.RunAsync();

        fixture.Server.IsGivenUp("there.txt").Should().BeFalse();
        fixture.Server.IsGivenUp("gone.txt").Should().BeTrue();
    }

    [Fact]
    public async Task Round_AfterACutWhenAFileCannotComeBackAtOnce_StillDoesNotDeleteIt()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "one");
        await fixture.RunAsync();
        File.Delete(fixture.PathOf("a.txt"));
        using var reopened = fixture.Reopen(isCut: true);

        fixture.Server.Unreadable = "a.txt";
        await reopened.RunAsync();
        fixture.Server.Unreadable = null;
        await reopened.RunAsync();

        reopened.Read().Should().ContainKey("a.txt");
        fixture.Server.Entries.Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task Round_AfterACutThenACleanStopWithoutTheServer_StillDoesNotDelete()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "one");
        await fixture.RunAsync();
        File.Delete(fixture.PathOf("a.txt"));
        using var offline = fixture.Reopen(isCut: true);
        fixture.Server.Failure = Remote.ServerProblem.Unreachable;
        var round = () => offline.RunAsync();
        await round.Should().ThrowAsync<Remote.ServerUnavailableException>();
        fixture.Server.Failure = null;
        using var reopened = offline.Reopen(isCut: false);

        await reopened.RunAsync();

        reopened.Read().Should().ContainKey("a.txt");
        fixture.Server.Entries.Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task Round_AfterACutThatBroughtAnOldVersionBack_KeepsTheNewOneInItsPlace()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "the newest");
        await fixture.RunAsync();
        fixture.Write("a.txt", "old");
        using var reopened = fixture.Reopen(isCut: true);

        await reopened.RunAsync();
        await reopened.RunAsync();

        fixture.Server.Entries["a.txt"].Content.Should().Be("the newest");
        reopened.Read().Values.Should().BeEquivalentTo("the newest", "old");
    }

    [Fact]
    public async Task Round_WhenTheFolderComesFromABackupOfTheComputer_TakesNothingForTheUsersWork()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "one");
        await fixture.RunAsync();
        var backup = fixture.BackUp();
        fixture.Server.Put("a.txt", "one, then more");
        fixture.Server.Put("b.txt", "two");
        await fixture.RunAsync();

        fixture.Restore(backup);
        await fixture.RunAsync();
        await fixture.RunAsync();

        fixture.Server.Entries["a.txt"].Content.Should().Be("one, then more");
        fixture.Server.Entries.Should().ContainKey("b.txt");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Round_WhenTheMarkWasOnlyHalfWritten_TakesTheWorkOfTheUserAsItIs(bool isInTheFolder)
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "one");
        fixture.Server.Put("b.txt", "two");
        await fixture.RunAsync();
        fixture.Database.BeginMark(fixture.Folder.ReadMark(), "next");
        if (isInTheFolder)
        {
            fixture.Folder.WriteMark("next");
        }

        File.Delete(fixture.PathOf("a.txt"));
        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Equal("b.txt");
    }

    [Fact]
    public async Task Round_WhenTheMarkCannotBeWritten_StillSendsAndDeletes()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "one");
        fixture.Server.Put("b.txt", "two");
        await fixture.RunAsync();
        var mark = Path.Combine(fixture.Root, SyncFolder.OwnFolderName, "mark");
        File.Delete(mark);
        Directory.CreateDirectory(Path.Combine(mark, "in the way"));
        fixture.Database.BeginMark(current: null, "next");

        File.Delete(fixture.PathOf("a.txt"));
        fixture.Write("c.txt", "three");
        await fixture.RunAsync();

        fixture.Server.Entries.Keys.Should().Equal("b.txt", "c.txt");
    }

    [Fact]
    public async Task Round_WhenADiskGoesAwayWhileTheFolderIsRead_DeletesNothing()
    {
        var disks = new Queue<string[]>();
        using var fixture = new EngineFixture(mounts: () => disks.TryDequeue(out var mounted) ? mounted : []);
        fixture.Write("Photos/a.jpg", "one");
        await fixture.RunAsync();

        // Mounted when the folder is read, gone right after.
        disks.Enqueue([fixture.PathOf("Photos")]);
        await fixture.RunAsync();
        File.Delete(fixture.PathOf("Photos/a.jpg"));
        await fixture.RunAsync();

        fixture.Server.Entries.Should().ContainKey("Photos/a.jpg");
    }

    [Fact]
    public async Task Round_WhenADiskMountedOverASynchronisedFolderGoesAway_DeletesNothing()
    {
        using var fixture = new EngineFixture();
        fixture.Write("Photos/a.jpg", "one");
        await fixture.RunAsync();
        fixture.Mounts.Add(fixture.PathOf("Photos"));
        await fixture.RunAsync();

        // The files had been moved to the disk, and the place it was mounted on is empty.
        fixture.Mounts.Clear();
        File.Delete(fixture.PathOf("Photos/a.jpg"));
        await fixture.RunAsync();

        fixture.Server.Entries.Should().ContainKey("Photos/a.jpg");
    }

    [Fact]
    public async Task Round_WhenTheServerSaysTheWholeSpaceIsGone_Stops()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        await fixture.RunAsync();
        fixture.Server.IsTopGone = true;
        fixture.Server.Entries.Clear();
        var round = () => fixture.RunAsync();

        await round.Should().ThrowAsync<Remote.ServerUnavailableException>();
        fixture.Read().Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task Round_WhenEveryFileWouldBeDeleted_AsksFirst()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        fixture.Write("f/b.txt", "two");
        await fixture.RunAsync();
        File.Delete(fixture.PathOf("a.txt"));
        File.Delete(fixture.PathOf("f/b.txt"));

        var result = await fixture.RunAsync();

        result.NeedsAgreement.Should().Be(2);
        fixture.Server.Entries.Should().ContainKeys("a.txt", "f/b.txt");
    }

    [Fact]
    public async Task Trash_WhenTheServerIsYearsBehind_IsDatedByTheComputer()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Date = new DateTimeOffset(2001, 5, 6, 0, 0, 0, TimeSpan.Zero);
        fixture.Server.Put("a.txt", "one");
        await fixture.RunAsync();
        fixture.Server.Entries.Clear();

        await fixture.RunAsync();

        fixture.Read(trash: true).Keys.Should().ContainSingle(path => !path.Contains("/2001-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Round_AfterACleanStop_DeletesWhatTheUserDeleted()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "one");
        await fixture.RunAsync();
        File.Delete(fixture.PathOf("a.txt"));
        using var reopened = fixture.Reopen(isCut: false);

        await reopened.RunAsync();

        fixture.Server.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task StartOver_WhenTheStateIsOfAnotherFolder_DeletesNothing()
    {
        using var fixture = new EngineFixture();
        fixture.Write("a.txt", "one");
        await fixture.RunAsync();
        Directory.Delete(fixture.Root, recursive: true);
        Directory.CreateDirectory(fixture.Root);

        fixture.Database.StartOver(fixture.Folder.CreateIdentity(), "home");
        await fixture.RunAsync(mayDeleteMany: true);

        fixture.Server.Entries.Should().ContainKey("a.txt");
        fixture.Read().Should().ContainKey("a.txt");
    }

    [Fact]
    public async Task Trash_WhenTheClockOfTheComputerIsWrong_IsDatedByTheServer()
    {
        using var fixture = new EngineFixture();
        fixture.Server.Date = new DateTimeOffset(2031, 5, 6, 0, 0, 0, TimeSpan.Zero);
        fixture.Server.Put("a.txt", "one");
        await fixture.RunAsync();
        fixture.Server.Entries.Clear();

        await fixture.RunAsync();

        fixture.Read(trash: true).Keys.Should().ContainSingle(path => path.Contains("/2031-05-06/", StringComparison.Ordinal));
    }

    [Fact]
    public void Clean_WhenAFileIsReadOnlyOrStillWritten_DeletesTheFirstAndKeepsTheOther()
    {
        using var fixture = new EngineFixture();
        var old = Path.Combine(fixture.Root, SyncFolder.OwnFolderName, "trash", "2020-01-01");
        var used = Path.Combine(fixture.Root, SyncFolder.OwnFolderName, "trash", "2020-01-02");
        foreach (var (folder, written) in new[] { (old, new DateTime(2019, 1, 1, 0, 0, 0, DateTimeKind.Utc)), (used, new DateTime(2020, 3, 1, 0, 0, 0, DateTimeKind.Utc)) })
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "a"), "one");
            File.SetLastWriteTimeUtc(Path.Combine(folder, "a"), written);
        }

        File.SetAttributes(Path.Combine(old, "a"), FileAttributes.ReadOnly);

        var kept = fixture.Folder.Clean(30);

        kept.Should().Equal(used);
        Directory.Exists(old).Should().BeFalse();
    }

    [Theory]
    [InlineData("0001-01-01T00:00:00Z")]
    [InlineData("9999-12-31T00:00:00Z")]
    public async Task Download_WhenTheDateCannotBeHeld_KeepsTheFile(string date)
    {
        using var fixture = new EngineFixture();
        fixture.Server.Put("a.txt", "one");
        fixture.Server.ModifiedAt = DateTimeOffset.Parse(date, CultureInfo.InvariantCulture);

        var result = await fixture.RunAsync();

        result.Problems.Should().BeEmpty();
        fixture.Read().Should().ContainKey("a.txt");
    }

    [Fact]
    public void CanHold_WhenANameIsNotComposedUnicode_RefusesIt()
    {
        // Built here: an attribute would have its invalid characters replaced by the compiler.
        string[] names = ["a" + (char)0xD800 + ".txt", ((char)0xDC00).ToString(), "e" + (char)0x0301 + ".txt"];

        names.Select(new LocalNames(IsWindows: false, []).CanHold).Should().OnlyContain(isHeld => !isHeld);
    }

    [Fact]
    public void CanHold_WhenANameHoldsAnEmoji_AcceptsIt() => new LocalNames(IsWindows: true, []).CanHold("vacances 🏖.txt").Should().BeTrue();

    [Fact]
    public async Task FindOverlap_WhenAnotherProfileHoldsTheFolder_NamesIt()
    {
        var place = Directory.CreateTempSubdirectory("tidhold-profiles-").FullName;
        var places = new Profiles.SyncPlaces(place, place);
        var inner = Path.Combine(place, "outer", "inner");
        await new Profiles.SyncProfile(new Uri("https://cloud.example.org/"), "ana", Path.Combine(place, "outer"), "PC").SaveAsync(places.ProfileFile("main"), TestContext.Current.CancellationToken);

        var found = await Profiles.SyncProfile.FindOverlapAsync(inner, places, TestContext.Current.CancellationToken);
        var other = await Profiles.SyncProfile.FindOverlapAsync(Path.Combine(place, "elsewhere"), places, TestContext.Current.CancellationToken);
        Directory.Delete(place, recursive: true);

        found.Should().Be(Path.Combine(place, "outer"));
        other.Should().BeNull();
    }

    // The mark written at the end tells that the disk kept the work of the round. When it is refused, the disk may have lost it.
    [Fact]
    public async Task Round_WhenTheDiskRefusesItsLastMark_KeepsWhatTheServerHasAfterwards()
    {
        using var fixture = new EngineFixture();
        await fixture.RunAsync();
        fixture.Server.Put("a.txt", "one");
        fixture.Server.Put("b.txt", "two");
        var file = Path.Combine(fixture.Root, SyncFolder.OwnFolderName, "mark");
        var (first, begun) = (fixture.Folder.ReadMark(), string.Empty);
        fixture.Server.Meanwhile = Interrupt;

        await fixture.RunAsync();
        fixture.Server.Meanwhile = null;
        File.SetAttributes(file, FileAttributes.Normal);
        fixture.Folder.WriteMark(begun);
        File.Delete(fixture.PathOf("b.txt"));
        await fixture.RunAsync();

        begun.Should().NotBeEmpty();
        fixture.Server.Entries.Should().ContainKeys("a.txt", "b.txt");

        void Interrupt()
        {
            if (fixture.Folder.ReadMark() is not { } mark || string.Equals(mark, first, StringComparison.Ordinal))
            {
                fixture.Server.Meanwhile = Interrupt;
                return;
            }

            // Windows does not replace a read-only file. Linux does, and has nothing to show here.
            begun = mark;
            File.SetAttributes(file, FileAttributes.ReadOnly);
        }
    }

    [Fact]
    public async Task CheckFolder_WhenTheDiskFailsToReadItsIdentity_SaysTheFolderIsUnavailable()
    {
        using var fixture = new EngineFixture();
        await fixture.RunAsync();
        fixture.Server.Put("a.txt", "one");
        FileStream? held = null;
        fixture.Server.Meanwhile = Hold;
        var round = () => fixture.RunAsync();

        await round.Should().ThrowAsync<FolderUnavailableException>();

        if (held is not null)
        {
            await held.DisposeAsync();
        }

        fixture.Database.WasCutShort.Should().BeTrue();

        void Hold()
        {
            // Read once the round began, so that it is the end of the round that meets the failure.
            fixture.Server.Meanwhile = Hold;
            held ??= new FileStream(Path.Combine(fixture.Root, SyncFolder.OwnFolderName, "folder-id"), FileMode.Open, FileAccess.Read, FileShare.None);
        }
    }
}
