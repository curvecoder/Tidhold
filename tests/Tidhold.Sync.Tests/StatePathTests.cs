using System.Diagnostics;
using System.Globalization;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Tidhold.Sync.Planning;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Tests;

/// <summary>What the state keeps by path, with names that sort next to one another and with many of them.</summary>
public sealed class StatePathTests : IDisposable
{
    // Far above what the work takes, and far below what one look at the whole state for each path takes.
    private static readonly TimeSpan Enough = TimeSpan.FromSeconds(10);

    // "a" comes first, then what sorts right before and right after what it holds.
    private static readonly string[] Neighbours = ["a", "a/b", "a/b/c.txt", "a/é.txt", "a-b", "a.txt", "a0", "a0/b", "ab", "A/b"];

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("tidhold-state-");
    private readonly SyncDatabase _database;

    public StatePathTests() => _database = new SyncDatabase(Path.Combine(_folder.FullName, "state.db"));

    public void Dispose()
    {
        _database.Dispose();
        _folder.Delete(recursive: true);
    }

    // The clock of the computer was years ahead during the last listing, then was put right.
    [Fact]
    public async Task Round_WhenTheLastListingIsInTheFuture_ReadsTheServerWhole()
    {
        using var fixture = new EngineFixture();
        fixture.Server.IsExact = true;
        await fixture.RunAsync();
        fixture.Database.ReplaceRemote(fixture.Database.ReadRemote(), fixture.Database.Cursor ?? string.Empty, DateTimeOffset.UtcNow.AddYears(4), []);
        fixture.Server.Put("untold.txt", "the journal never told of it");

        await fixture.RunAsync();

        fixture.Read().Should().ContainKey("untold.txt");
    }

    // Nothing else could close it afterwards, and its link would stay in use until the end of the program.
    [Fact]
    public void Dispose_WhenTheDiskRefusesTheLastWrite_ClosesTheFile()
    {
        var place = Directory.CreateTempSubdirectory("tidhold-state-");
        var file = Path.Combine(place.FullName, "sync.db");
        var database = new SyncDatabase(file);
        using (var other = new SqliteConnection($"Data Source={file};Pooling=False"))
        {
            other.Open();
            using var command = other.CreateCommand();
            command.CommandText = "DROP TABLE Facts";
            command.ExecuteNonQuery();
        }

        var close = database.Dispose;

        close.Should().NotThrow();
        place.Delete(recursive: true);
    }

    [Fact]
    public void ApplyRemote_WhenAFolderChanged_ForgetsItAndWhatItHeldOnly()
    {
        AgreeOnNeighbours();

        _database.ApplyRemote(["a"], [], "2");

        _database.ReadRemote().Keys.Should().BeEquivalentTo("a-b", "a.txt", "a0", "a0/b", "ab", "A/b");
    }

    [Fact]
    public void ApplyRemote_WhenTheTopChanged_ForgetsEverything()
    {
        AgreeOnNeighbours();

        _database.ApplyRemote([string.Empty], [], "2");

        _database.ReadRemote().Should().BeEmpty();
    }

    [Fact]
    public void ForgetAgreedBelow_WhenAFolderIsGiven_KeepsItsNeighbours()
    {
        AgreeOnNeighbours();

        _database.ForgetAgreedBelow("a");

        _database.ReadAgreed().Keys.Should().BeEquivalentTo("a-b", "a.txt", "a0", "a0/b", "ab", "A/b");
    }

    [Fact]
    public void Move_WhenAFolderIsGiven_MovesItWithWhatItHoldsOnly()
    {
        AgreeOnNeighbours();

        _database.Move("a", "a/b/new");

        string[] expected = ["a/b/new", "a/b/new/b", "a/b/new/b/c.txt", "a/b/new/é.txt", "a-b", "a.txt", "a0", "a0/b", "ab", "A/b"];
        _database.ReadAgreed().Keys.Should().BeEquivalentTo(expected);
        _database.ReadRemote().Keys.Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void ApplyRemote_WhenThousandsOfFilesChanged_DoesNotReadTheWholeStateForEach()
    {
        var entries = Enumerable.Range(0, 20000).ToDictionary(number => string.Create(CultureInfo.InvariantCulture, $"obj/{number % 50}/file{number}.txt"), _ => new RemoteEntry(EntryKind.File, "\"1\""), StringComparer.Ordinal);
        _database.ReplaceRemote(entries, "1", DateTimeOffset.UnixEpoch, []);
        var watch = Stopwatch.StartNew();

        _database.ApplyRemote(entries.Keys, entries, "2");

        watch.Elapsed.Should().BeLessThan(Enough);
        _database.ReadRemote().Should().HaveCount(entries.Count);
    }

    private void AgreeOnNeighbours()
    {
        foreach (var path in Neighbours)
        {
            _database.Agree(path, new AgreedEntry(EntryKind.File, "1", "\"1\"", string.Empty));
        }
    }
}
