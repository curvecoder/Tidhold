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

    // A machine that loses power runs no code to put anything back: the database in use must be whole at every moment.
    [Fact]
    public async Task RestoreFrom_WhileTheBackupIsBeingWritten_LeavesTheDatabaseInUseWhole()
    {
        using var fixture = new ControlFixture();
        var database = fixture.Options.Value.DatabaseFile;
        await File.WriteAllTextAsync(database, "the database in use", Token);
        var meanwhile = string.Empty;
        using var broken = new BrokenStream();
        broken.Failing = () => meanwhile = ReadShared(database);
        var restorer = new DatabaseRestorer(fixture.Options, fixture.Clock);

        var restore = () => restorer.RestoreFrom(broken);

        restore.Should().Throw<IOException>().WithMessage("The disk failed.");
        meanwhile.Should().Be("the database in use");
        Directory.GetFiles(Path.GetDirectoryName(database) ?? ".").Should().Equal(database);
    }

    [Fact]
    public void RestoreFrom_WhenThereWasNoDatabase_LeavesNothingOfTheBackupBehind()
    {
        using var fixture = new ControlFixture();
        using var broken = new BrokenStream();
        var restorer = new DatabaseRestorer(fixture.Options, fixture.Clock);

        var restore = () => restorer.RestoreFrom(broken);

        restore.Should().Throw<IOException>().WithMessage("The disk failed.");
        File.Exists(fixture.Options.Value.DatabaseFile).Should().BeFalse("the server creates its own");
    }

    private static string ReadShared(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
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
