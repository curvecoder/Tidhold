using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

public sealed class SyncMeterTests
{
    // 1000 bytes to send and 500 to receive.
    private static readonly SyncOperation Upload = new(SyncAction.Upload, "a/first.txt", Stamp: "1000-1");
    private static readonly SyncOperation Download = new(SyncAction.Download, "second.txt", Tag: "\"1-1f4\"");

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));
    private readonly List<SyncChange> _changes = [];
    private readonly SyncMeter _meter;

    public SyncMeterTests() => _meter = new SyncMeter(new SyncSettings { SpeedWindow = TimeSpan.FromSeconds(10) }, _clock, _changes.Add);

    [Fact]
    public void Read_WhenNoFileMoves_TellsNothing()
    {
        _meter.Read().Should().BeNull("no round runs");

        _meter.Begin([new SyncOperation(SyncAction.CreateLocalFolder, "a")]);

        _meter.Read().Should().BeNull("a folder has no length");
    }

    [Fact]
    public void Read_WhenAFileIsUnderWay_CountsItWithThoseDone()
    {
        _meter.Begin([Upload, Download]);
        _meter.Start(Upload);
        _meter.Add(1000);
        _meter.Finish(Upload, succeeded: true);
        _meter.Start(Download);
        _meter.Add(100);

        _meter.Read().Should().BeEquivalentTo(new { FilesDone = 1, FilesTotal = 2, BytesDone = 1100L, BytesTotal = 1500L, Path = "second.txt", IsUpload = false, FileDone = 100L, FileSize = 500L });
    }

    [Fact]
    public void ReadDeletions_WhenSomeAreDone_CountsThemApartFromTheFiles()
    {
        var delete = new SyncOperation(SyncAction.DeleteRemote, "old.txt");
        _meter.ReadDeletions().Should().BeNull("no round runs");

        _meter.Begin([Upload, delete, new SyncOperation(SyncAction.DeleteLocal, "older.txt")]);
        _meter.Start(delete);
        _meter.Finish(delete, succeeded: false);

        _meter.ReadDeletions().Should().Be(new DeletionProgress(1, 2), "one that failed is behind too");
        _meter.End();
        _meter.ReadDeletions().Should().BeNull();
    }

    [Fact]
    public void Read_WhenAFileIsSentTwice_NeverGoesPastItsLength()
    {
        _meter.Begin([Upload]);
        _meter.Start(Upload);
        _meter.Add(900);
        _meter.Add(900);

        _meter.Read().Should().BeEquivalentTo(new { BytesDone = 1000L, FileDone = 1000L });
    }

    [Fact]
    public void Read_WhenAnUploadIsTakenUpAgain_CountsWhatTheServerHadWithoutSpeed()
    {
        _meter.Begin([Upload]);
        _meter.Start(Upload);
        _meter.Skip(600);

        _meter.Read().Should().BeEquivalentTo(new { FileDone = 600L, BytesPerSecond = 0L });
    }

    [Fact]
    public void Read_WhenTheSpeedIsSteady_TellsTheTimeLeft()
    {
        _meter.Begin([Upload]);
        _meter.Start(Upload);
        Move(seconds: 8, bytesEachSecond: 50);

        var progress = _meter.Read() ?? throw new InvalidOperationException("A file is under way.");

        progress.BytesPerSecond.Should().Be(50);
        progress.Remaining.Should().NotBeNull().And.BeCloseTo(TimeSpan.FromSeconds(11), TimeSpan.FromSeconds(1.5));
    }

    [Fact]
    public void Read_WhenTheSpeedJustBeganOrChangesMuch_DoesNotTellTheTimeLeft()
    {
        _meter.Begin([Upload]);
        _meter.Start(Upload);
        Move(seconds: 2, bytesEachSecond: 10);
        var soon = _meter.Read() ?? throw new InvalidOperationException("A file is under way.");
        Move(seconds: 3, bytesEachSecond: 10);
        Move(seconds: 5, bytesEachSecond: 100);
        var uneven = _meter.Read() ?? throw new InvalidOperationException("A file is under way.");

        soon.Remaining.Should().BeNull("too little was measured");
        uneven.Remaining.Should().BeNull("the speed was multiplied by ten");
    }

    [Fact]
    public void Finish_WhenTheOperationSucceeds_TellsTheChange()
    {
        _meter.Begin([Upload, Download]);
        _meter.Finish(Upload, succeeded: true);
        _meter.Finish(Download, succeeded: false);
        _meter.Finish(new SyncOperation(SyncAction.Agree, "c"), succeeded: true);

        _changes.Should().Equal(new SyncChange(SyncAction.Upload, "a/first.txt", string.Empty, _clock.GetUtcNow()));
    }

    private void Move(int seconds, long bytesEachSecond)
    {
        for (var second = 0; second < seconds; second++)
        {
            _meter.Add(bytesEachSecond);
            _clock.Advance(TimeSpan.FromSeconds(1));
        }

        _meter.Add(bytesEachSecond);
    }
}
