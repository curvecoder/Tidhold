using AwesomeAssertions;

namespace Tidhold.Ctl.Tests;

/// <summary>A restore that fails half-way must leave the database that was in use (ADR 0012).</summary>
public sealed class DatabaseRestorerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RestoreFrom_WhenTheBackupCannotBeReadToItsEnd_PutsTheDatabaseAndItsLogBack()
    {
        using var fixture = new ControlFixture();
        var database = fixture.Options.Value.DatabaseFile;
        await File.WriteAllTextAsync(database, "the database in use", Token);
        await File.WriteAllTextAsync(database + "-wal", "its log", Token);
        using var broken = new BrokenStream();
        var restorer = new DatabaseRestorer(fixture.Options, fixture.Clock);

        var restore = () => restorer.RestoreFrom(broken);

        restore.Should().Throw<IOException>().WithMessage("The disk failed.");
        (await File.ReadAllTextAsync(database, Token)).Should().Be("the database in use");
        (await File.ReadAllTextAsync(database + "-wal", Token)).Should().Be("its log");
    }

    [Fact]
    public async Task RestoreFrom_WhenThePreviousDatabaseCannotComeBackEither_SaysThatTheServerMustStayStopped()
    {
        using var fixture = new ControlFixture();
        var database = fixture.Options.Value.DatabaseFile;
        await File.WriteAllTextAsync(database, "the database in use", Token);
        using var broken = new BrokenStream();
        broken.Failing = () => Directory.EnumerateFiles(Path.GetDirectoryName(database) ?? ".", "*.replaced-*").ToList().ForEach(File.Delete);
        var restorer = new DatabaseRestorer(fixture.Options, fixture.Clock);

        var restore = () => restorer.RestoreFrom(broken);

        restore.Should().Throw<DatabaseNotPutBackException>().WithMessage("The disk failed.*");
    }

    [Fact]
    public void RestoreFrom_WhenThereWasNoDatabase_LeavesNothingOfTheBackupBehind()
    {
        using var fixture = new ControlFixture();
        using var broken = new BrokenStream();
        var restorer = new DatabaseRestorer(fixture.Options, fixture.Clock);

        var restore = () => restorer.RestoreFrom(broken);

        restore.Should().Throw<IOException>().WithMessage("The disk failed.");
        new FileInfo(fixture.Options.Value.DatabaseFile).Length.Should().Be(0);
    }

    /// <summary>Gives one byte, then fails, as a disk that breaks during the copy.</summary>
    private sealed class BrokenStream : MemoryStream
    {
        private bool _started;

        public Action Failing { get; set; } = () => { };

        public override int Read(Span<byte> buffer)
        {
            if (_started)
            {
                Failing();
                throw new IOException("The disk failed.");
            }

            _started = true;
            buffer[0] = 1;
            return 1;
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override void CopyTo(Stream destination, int bufferSize)
        {
            var buffer = new byte[bufferSize];
            while (Read(buffer) is > 0 and var read)
            {
                destination.Write(buffer, 0, read);
            }
        }
    }
}
