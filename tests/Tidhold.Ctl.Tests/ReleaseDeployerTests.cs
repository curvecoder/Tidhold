using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

/// <summary>Updates, rollbacks and prune of releases side by side (ADR 0004, ADR 0012).</summary>
public sealed class ReleaseDeployerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Update_WhenTheNewReleaseIsHealthy_SwitchesToItAndKeepsThePreviousOne()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0");

        var updated = await fixture.Deployer.UpdateAsync(fixture.Archive("1.1.0"), Token);

        updated.Should().BeTrue(fixture.Output.ToString());
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.1.0"));
        fixture.Layout.Previous.Should().Be(ReleaseVersion.TryParse("1.0.0"));
        (await File.ReadAllTextAsync(Path.Combine(fixture.Layout.ReleasesDirectory, "1.1.0", "server", "marker.txt"), Token)).Should().Be("tidhold-1.1.0.tar.gz");
        fixture.Service.Actions.Should().Equal(ServiceAction.Restart, ServiceAction.Restart);
    }

    [Fact]
    public async Task Update_WhenTheNewReleaseFailsItsChecks_ReturnsToThePreviousRelease()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        fixture.Probe.BrokenVersions.Add("1.2.0");

        var updated = await fixture.Deployer.UpdateAsync(fixture.Archive("1.2.0"), Token);

        updated.Should().BeFalse();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.1.0"));
        fixture.Layout.Previous.Should().Be(ReleaseVersion.TryParse("1.0.0"));
        fixture.Service.Actions.Should().HaveCount(4, "the broken release and then the previous one are restarted");
        fixture.Output.ToString().Should().Contain("/health/ready answered 503.").And.Contain("1.1.0");
    }

    [Fact]
    public async Task Update_WhenTheNewReleaseFailsItsChecks_LeavesAReportBesideTheDatabaseForTheServer()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        fixture.Probe.BrokenVersions.Add("1.2.0");

        await fixture.Deployer.UpdateAsync(fixture.Archive("1.2.0"), Token);

        var report = Path.Combine(Path.GetDirectoryName(fixture.Options.Value.DatabaseFile) ?? string.Empty, "update-failure.json");
        using var json = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(report, Token));
        json.RootElement.GetProperty("failedVersion").GetString().Should().Be("1.2.0");
        json.RootElement.GetProperty("runningVersion").GetString().Should().Be("1.1.0");
    }

    [Fact]
    public async Task Update_WhenTheReportPathIsALinkPlantedByTheService_LeavesItsTargetUnchanged()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        fixture.Probe.BrokenVersions.Add("1.2.0");
        var report = Path.Combine(Path.GetDirectoryName(fixture.Options.Value.DatabaseFile) ?? string.Empty, "update-failure.json");
        var target = Path.Combine(fixture.Layout.ReleasesDirectory, "root-owned.txt");
        await File.WriteAllTextAsync(target, "kept", Token);
        try
        {
            File.CreateSymbolicLink(report, target);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            // Windows without developer mode cannot create links: there is nothing to follow there, and Linux, where
            // tidholdctl runs as root, always can.
            return;
        }

        await fixture.Deployer.UpdateAsync(fixture.Archive("1.2.0"), Token);

        (await File.ReadAllTextAsync(target, Token)).Should().Be("kept");
        new FileInfo(report).LinkTarget.Should().BeNull("the link is replaced by the report, not followed");
    }

    [Fact]
    public async Task Update_WhenTheFirstReleaseFailsItsChecks_RemovesItSoTheInstallationCanBeRunAgain()
    {
        // Otherwise current-release names a release that never ran, and the next attempt says "already installed".
        using var fixture = new ControlFixture();
        fixture.Probe.BrokenVersions.Add("1.0.0");
        var archive = fixture.Archive("1.0.0");

        var first = await fixture.Deployer.UpdateAsync(archive, Token);
        fixture.Probe.BrokenVersions.Clear();
        var again = await fixture.Deployer.UpdateAsync(archive, Token);

        first.Should().BeFalse();
        fixture.Output.ToString().Should().Contain("Release 1.0.0 does not work and no release was active before it");
        again.Should().BeTrue(fixture.Output.ToString());
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.0.0"));
    }

    [Fact]
    public async Task Update_WhenAnEarlierUpdateToTheVersionFailed_InstallsItAgain()
    {
        // The failed release stays for inspection. Once its cause is fixed, the same update must be able to run again.
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        fixture.Probe.BrokenVersions.Add("1.2.0");
        var archive = fixture.Archive("1.2.0");
        await fixture.Deployer.UpdateAsync(archive, Token);
        fixture.Probe.BrokenVersions.Clear();

        var again = await fixture.Deployer.UpdateAsync(archive, Token);

        again.Should().BeTrue(fixture.Output.ToString());
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.2.0"));
        fixture.Layout.Previous.Should().Be(ReleaseVersion.TryParse("1.1.0"));
    }

    [Fact]
    public async Task Update_WhenTheArchiveDoesNotMatchItsChecksum_ChangesNothing()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0");
        var archive = fixture.Archive("1.1.0");
        await File.AppendAllTextAsync(archive, "damaged", Token);

        var updated = await fixture.Deployer.UpdateAsync(archive, Token);

        updated.Should().BeFalse();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.0.0"));
        fixture.Layout.IsInstalled(ReleaseVersion.TryParse("1.1.0") ?? throw new InvalidOperationException()).Should().BeFalse();
        fixture.Output.ToString().Should().Contain("checksum");
    }

    [Fact]
    public async Task Update_WhenTheChecksumFileIsMissing_ChangesNothing()
    {
        using var fixture = new ControlFixture();
        var archive = fixture.Archive("1.0.0");
        File.Delete(Path.Combine(fixture.Downloads, "SHA256SUMS.txt"));

        var updated = await fixture.Deployer.UpdateAsync(archive, Token);

        updated.Should().BeFalse();
        fixture.Layout.Current.Should().BeNull();
        fixture.Service.Actions.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_WhenAnEntryEscapesTheReleaseFolder_ChangesNothingOutsideIt()
    {
        using var fixture = new ControlFixture();
        var archive = ReleaseArchiveWriter.Write(fixture.Downloads, "1.0.0", ("../../escaped.txt", "outside"));

        var updated = await fixture.Deployer.UpdateAsync(archive, Token);

        updated.Should().BeFalse();
        File.Exists(Path.Combine(fixture.Options.Value.InstallDirectory, "escaped.txt")).Should().BeFalse();
        File.Exists(Path.Combine(fixture.Layout.ReleasesDirectory, "escaped.txt")).Should().BeFalse();
        fixture.Layout.Installed().Should().BeEmpty();
        Directory.EnumerateDirectories(fixture.Layout.ReleasesDirectory).Should().BeEmpty("the staging folder is removed");
    }

    [Theory]
    [InlineData(UnixFileMode.GroupWrite)]
    [InlineData(UnixFileMode.OtherWrite)]
    public async Task Update_WhenAnEntryLetsOthersThanRootWriteIt_ChangesNothing(UnixFileMode write)
    {
        using var fixture = new ControlFixture();
        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead | write;
        var archive = ReleaseArchiveWriter.WriteWithMode(fixture.Downloads, "1.0.0", "server/Tidhold.Server", mode);

        var updated = await fixture.Deployer.UpdateAsync(archive, Token);

        updated.Should().BeFalse();
        fixture.Layout.Installed().Should().BeEmpty();
        fixture.Service.Actions.Should().BeEmpty();
    }

    [Theory]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead)]
    [InlineData(UnixFileMode.None)]
    public async Task Update_WhenAnEntryDeniesItsOwnerReadingOrWriting_ChangesNothing(UnixFileMode mode)
    {
        using var fixture = new ControlFixture();
        var archive = ReleaseArchiveWriter.WriteWithMode(fixture.Downloads, "1.0.0", "server/Tidhold.Server", mode);

        var updated = await fixture.Deployer.UpdateAsync(archive, Token);

        updated.Should().BeFalse();
        fixture.Layout.Installed().Should().BeEmpty();
    }

    [Fact]
    public async Task Update_WhenTheManifestIsNotUtf8_ChangesNothing()
    {
        using var fixture = new ControlFixture();
        var archive = ReleaseArchiveWriter.WriteWithManifestBytes(fixture.Downloads, "tidhold.tar.gz", [.. "{\"version\":\""u8, 0xC6, .. "\"}"u8]);

        var updated = await fixture.Deployer.UpdateAsync(archive, Token);

        updated.Should().BeFalse();
        fixture.Layout.Installed().Should().BeEmpty();
        fixture.Service.Actions.Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"version":"../1.0.0"}""")]
    [InlineData("""{"version":"latest"}""")]
    [InlineData("""{"name":"1.0.0"}""")]
    [InlineData("not json")]
    public async Task Update_WhenTheManifestHasNoValidVersion_ChangesNothing(string manifest)
    {
        using var fixture = new ControlFixture();
        var archive = ReleaseArchiveWriter.WriteWithManifest(fixture.Downloads, "tidhold.tar.gz", manifest);

        var updated = await fixture.Deployer.UpdateAsync(archive, Token);

        updated.Should().BeFalse();
        fixture.Layout.Installed().Should().BeEmpty();
        fixture.Service.Actions.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_WhenTheVersionIsAlreadyInstalled_ChangesNothing()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        var again = ReleaseArchiveWriter.WriteWithManifest(Path.Combine(fixture.Downloads, "again"), "copy.tar.gz", """{"version":"1.0.0"}""");

        var updated = await fixture.Deployer.UpdateAsync(again, Token);

        updated.Should().BeFalse();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.1.0"));
        fixture.Output.ToString().Should().Contain("already installed");
    }

    [Fact]
    public async Task Update_WhenTheVersionIsOlderThanTheRunningOne_ChangesNothing()
    {
        // After prune, an old signed release would install again with its known flaws (ADR 0017).
        using var fixture = new ControlFixture(releasesToKeep: 0);
        await fixture.InstallAsync("1.0.0", "1.1.0", "1.2.0");
        (await fixture.Deployer.PruneAsync(Token)).Should().BeTrue();
        var old = ReleaseArchiveWriter.WriteWithManifest(Path.Combine(fixture.Downloads, "old"), "old.tar.gz", """{"version":"1.0.0"}""");

        var updated = await fixture.Deployer.UpdateAsync(old, Token);

        updated.Should().BeFalse();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.2.0"));
        fixture.Output.ToString().Should().Contain("older than the running release 1.2.0").And.Contain("--allow-downgrade");
    }

    [Fact]
    public async Task Update_WhenGoingBackIsAllowed_InstallsTheOlderRelease()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.1.0");
        var old = ReleaseArchiveWriter.WriteWithManifest(Path.Combine(fixture.Downloads, "old"), "old.tar.gz", """{"version":"1.0.0"}""");

        var updated = await fixture.Deployer.UpdateAsync(old, Token, allowDowngrade: true);

        updated.Should().BeTrue(fixture.Output.ToString());
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.0.0"));
    }

    [Fact]
    public async Task Update_WhenItEnds_LeavesNoCopyOfTheDownload()
    {
        using var fixture = new ControlFixture();

        await fixture.InstallAsync("1.0.0");

        Directory.EnumerateDirectories(fixture.Layout.ReleasesDirectory, ".download-*").Should().BeEmpty();
    }

    [Fact]
    public async Task Update_WhenAnotherOperationRuns_ChangesNothing()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0");
        using var other = fixture.Layout.TryLock();

        var updated = await fixture.Deployer.UpdateAsync(fixture.Archive("1.1.0"), Token);

        updated.Should().BeFalse();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.0.0"));
    }

    [Fact]
    public async Task Rollback_WhenThereIsAPreviousRelease_SwitchesBackAndCanSwitchForwardAgain()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");

        var first = await fixture.Deployer.RollbackAsync(restoreDatabase: false, Token);
        var current = fixture.Layout.Current;
        var second = await fixture.Deployer.RollbackAsync(restoreDatabase: false, Token);

        first.Should().BeTrue(fixture.Output.ToString());
        current.Should().Be(ReleaseVersion.TryParse("1.0.0"));
        second.Should().BeTrue();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.1.0"));
    }

    [Fact]
    public async Task Rollback_WhenThereIsNoPreviousRelease_ChangesNothing()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0");
        fixture.Service.Actions.Clear();

        var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: false, Token);

        rolledBack.Should().BeFalse();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.0.0"));
        fixture.Service.Actions.Should().BeEmpty();
    }

    [Fact]
    public async Task Rollback_WithTheDatabaseWhenTheStopIsReportedAsFailed_StartsTheServerAgain()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        await File.WriteAllTextAsync(fixture.Options.Value.DatabaseFile, "schema 2", Token);
        Backup(fixture, "tidhold-20261219-100230-000.db", "schema 1", fixture.Clock.GetUtcNow().AddSeconds(5));
        fixture.Service.Actions.Clear();
        fixture.Service.Failing = ServiceAction.Stop;

        var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: true, Token);

        rolledBack.Should().BeFalse();
        fixture.Service.Actions.Should().Equal(ServiceAction.Stop, ServiceAction.Start);
        (await File.ReadAllTextAsync(fixture.Options.Value.DatabaseFile, Token)).Should().Be("schema 2");
    }

    [Fact]
    public async Task Rollback_WithTheDatabase_PutsBackTheBackupWrittenSinceTheSwitchAndSetsTheRestAside()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        var database = fixture.Options.Value.DatabaseFile;
        await File.WriteAllTextAsync(database, "schema 2", Token);
        await File.WriteAllTextAsync(database + "-wal", "log of schema 2", Token);
        var older = Backup(fixture, "tidhold-20261219-095500-000.db", "schema 0", fixture.Clock.GetUtcNow().AddMinutes(-10));
        var beforeMigration = Backup(fixture, "tidhold-20261219-100230-000.db", "schema 1", fixture.Clock.GetUtcNow().AddSeconds(5));

        var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: true, Token);

        rolledBack.Should().BeTrue(fixture.Output.ToString());
        (await File.ReadAllTextAsync(database, Token)).Should().Be("schema 1");
        File.Exists(database + "-wal").Should().BeFalse("SQLite would replay the newer log onto the restored file");
        Directory.GetFiles(Path.GetDirectoryName(database) ?? ".", "tidhold.db*.replaced-*").Should().HaveCount(2);
        fixture.Service.Actions.TakeLast(2).Should().Equal(ServiceAction.Stop, ServiceAction.Start);
        File.Exists(older).Should().BeTrue();
        File.Exists(beforeMigration).Should().BeTrue();
    }

    [Fact]
    public async Task Rollback_WhenTheReleaseStartedSeveralTimes_PutsBackTheBackupOfItsFirstStart()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        await File.WriteAllTextAsync(fixture.Options.Value.DatabaseFile, "schema 2", Token);
        Backup(fixture, "tidhold-20261219-100230-000.db", "schema 1", fixture.Clock.GetUtcNow().AddSeconds(5));
        Backup(fixture, "tidhold-20261219-100240-000.db", "half of schema 2", fixture.Clock.GetUtcNow().AddSeconds(15));

        var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: true, Token);

        rolledBack.Should().BeTrue(fixture.Output.ToString());
        (await File.ReadAllTextAsync(fixture.Options.Value.DatabaseFile, Token)).Should().Be("schema 1");
    }

    [Fact]
    public async Task Update_WhenItIsInterruptedDuringTheRestart_StillChecksTheReleaseAndReturnsFromABrokenOne()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0");
        fixture.Probe.BrokenVersions.Add("1.1.0");
        using var interruption = new CancellationTokenSource();
        fixture.Service.During = _ => interruption.Cancel();

        var updated = await fixture.Deployer.UpdateAsync(fixture.Archive("1.1.0"), interruption.Token);

        updated.Should().BeFalse();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.0.0"), "a release nobody checked must not stay in use");
    }

    [Fact]
    public async Task Rollback_WhenNoBackupWasWrittenSinceTheSwitch_RefusesToRestoreTheDatabase()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        await File.WriteAllTextAsync(fixture.Options.Value.DatabaseFile, "schema 1", Token);
        Backup(fixture, "tidhold-20261219-095500-000.db", "schema 0", fixture.Clock.GetUtcNow().AddMinutes(-10));

        var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: true, Token);

        rolledBack.Should().BeFalse();
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.1.0"));
        (await File.ReadAllTextAsync(fixture.Options.Value.DatabaseFile, Token)).Should().Be("schema 1");
        fixture.Output.ToString().Should().Contain("without --restore-database");
    }

    [Fact]
    public async Task Rollback_WhenTheBackupFolderIsALink_RefusesAndChangesNothing()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        var database = fixture.Options.Value.DatabaseFile;
        await File.WriteAllTextAsync(database, "schema 2", Token);
        var backups = fixture.Options.Value.BackupDirectory;
        Directory.Delete(backups);
        var elsewhere = Path.Combine(Path.GetDirectoryName(database) ?? ".", "..", "elsewhere");
        FolderLink.Create(backups, elsewhere);
        Backup(fixture, "tidhold-20261219-100230-000.db", "planted", fixture.Clock.GetUtcNow().AddSeconds(5));

        var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: true, Token);

        rolledBack.Should().BeFalse();
        (await File.ReadAllTextAsync(database, Token)).Should().Be("schema 2");
        fixture.Service.Actions.Should().NotContain(ServiceAction.Stop);
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.1.0"));
        fixture.Output.ToString().Should().Contain(backups).And.Contain("link");
    }

    [Fact]
    public async Task Rollback_WhenTheDatabaseFolderIsALink_RefusesAndLeavesItsTargetUntouched()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        var data = Path.GetDirectoryName(fixture.Options.Value.DatabaseFile) ?? ".";
        var real = data + "-real";
        Directory.Move(data, real);
        FolderLink.Create(data, real);
        await File.WriteAllTextAsync(Path.Combine(real, "tidhold.db"), "schema 2", Token);
        Backup(fixture, "tidhold-20261219-100230-000.db", "schema 1", fixture.Clock.GetUtcNow().AddSeconds(5));

        var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: true, Token);

        rolledBack.Should().BeFalse();
        (await File.ReadAllTextAsync(Path.Combine(real, "tidhold.db"), Token)).Should().Be("schema 2");
        fixture.Service.Actions.Should().NotContain(ServiceAction.Stop);
    }

    [Fact]
    public async Task Rollback_WhenTheServerPlantsALinkWhileItStops_RefusesAndLeavesItsTargetUntouched()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        var database = fixture.Options.Value.DatabaseFile;
        var data = Path.GetDirectoryName(database) ?? ".";
        var real = data + "-real";
        await File.WriteAllTextAsync(database, "schema 2", Token);
        Backup(fixture, "tidhold-20261219-100230-000.db", "schema 1", fixture.Clock.GetUtcNow().AddSeconds(5));
        fixture.Service.During = action =>
        {
            if (action != ServiceAction.Stop)
            {
                return;
            }

            // A compromised server's last act before it stops: the database folder becomes a link to a folder of root's.
            Directory.Move(data, real);
            FolderLink.Create(data, real);
        };

        var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: true, Token);

        rolledBack.Should().BeFalse();
        (await File.ReadAllTextAsync(Path.Combine(real, "tidhold.db"), Token)).Should().Be("schema 2");
        Directory.GetFiles(real, "*.replaced-*").Should().BeEmpty("nothing is set aside through a link");
        fixture.Service.Actions.Should().EndWith(ServiceAction.Start);
        fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.1.0"));
    }

    [Fact]
    public async Task Rollback_WhenWritingTheDatabaseFails_StartsTheServerAgainAndReportsIt()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");
        var database = fixture.Options.Value.DatabaseFile;
        await File.WriteAllTextAsync(database, "schema 2", Token);
        // Takes the name the database in use would be set aside under.
        var taken = Directory.CreateDirectory($"{database}.replaced-{fixture.Clock.GetUtcNow():yyyyMMdd-HHmmss}");
        Backup(fixture, "tidhold-20261219-100230-000.db", "schema 1", fixture.Clock.GetUtcNow().AddSeconds(5));

        try
        {
            var rolledBack = await fixture.Deployer.RollbackAsync(restoreDatabase: true, Token);

            rolledBack.Should().BeFalse();
            fixture.Service.Actions.Should().EndWith(ServiceAction.Start);
            fixture.Layout.Current.Should().Be(ReleaseVersion.TryParse("1.1.0"));
            fixture.Output.ToString().Should().Contain("could not be restored").And.Contain(database);
        }
        finally
        {
            taken.Delete();
        }
    }

    [Fact]
    public async Task Prune_WhenMoreReleasesThanKept_KeepsTheCurrentThePreviousAndTheNewestOthers()
    {
        using var fixture = new ControlFixture(releasesToKeep: 1);
        await fixture.InstallAsync("1.0.0", "1.1.0", "1.2.0", "1.3.0");
        (await fixture.Deployer.RollbackAsync(restoreDatabase: false, Token)).Should().BeTrue();

        var pruned = await fixture.Deployer.PruneAsync(Token);

        pruned.Should().BeTrue();
        fixture.Layout.Installed().Select(version => version.Value).Should().BeEquivalentTo("1.3.0", "1.2.0", "1.1.0");
    }

    [Fact]
    public async Task Status_WhenReleasesAreInstalled_ListsThemAndTheActiveOne()
    {
        using var fixture = new ControlFixture();
        await fixture.InstallAsync("1.0.0", "1.1.0");

        await fixture.Deployer.StatusAsync(Token);

        fixture.Output.ToString().Should().Contain("Current release: 1.1.0").And.Contain("Previous release: 1.0.0").And.Contain("Server ready: yes");
    }

    private static string Backup(ControlFixture fixture, string name, string content, DateTimeOffset writtenAt)
    {
        var path = Path.Combine(fixture.Options.Value.BackupDirectory, name);
        File.WriteAllBytes(path, System.Text.Encoding.UTF8.GetBytes(content));
        File.SetLastWriteTimeUtc(path, writtenAt.UtcDateTime);
        return path;
    }
}
