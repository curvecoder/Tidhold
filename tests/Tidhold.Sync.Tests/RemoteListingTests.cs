using AwesomeAssertions;
using Microsoft.Data.Sqlite;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Tests;

/// <summary>A full listing of the server, compared in the database with what is known (ADR 0081).</summary>
public sealed class RemoteListingTests
{
    [Fact]
    public void ReplaceRemote_WhenTheListingDiffers_KeepsWhatIsListedOnly()
    {
        using var fixture = new EngineFixture();
        fixture.Database.Replace(new(StringComparer.Ordinal) { ["a"] = Folder, ["a/same"] = File("1"), ["a/changed"] = File("1"), ["gone"] = File("1") }, "1", DateTimeOffset.UnixEpoch);

        fixture.Database.Replace(new(StringComparer.Ordinal) { ["a"] = Folder, ["a/same"] = File("1"), ["a/changed"] = File("2"), ["new"] = File("1") }, "2", DateTimeOffset.UnixEpoch);

        fixture.Database.ReadRemote().Should().BeEquivalentTo(new Dictionary<string, RemoteEntry>(StringComparer.Ordinal) { ["a"] = Folder, ["a/same"] = File("1"), ["a/changed"] = File("2"), ["new"] = File("1") });
        fixture.Database.Cursor.Should().Be("2");
    }

    [Fact]
    public void ReadChanges_WhenSomeEntriesDiffer_TellsThoseOnly()
    {
        using var fixture = new EngineFixture();
        fixture.Database.Replace(new(StringComparer.Ordinal) { ["same"] = File("1"), ["changed"] = File("1"), ["folder now"] = File("1"), ["gone"] = File("1") }, "1", DateTimeOffset.UnixEpoch);
        using var listing = fixture.Database.BeginListing();
        foreach (var (path, entry) in new Dictionary<string, RemoteEntry>(StringComparer.Ordinal) { ["same"] = File("1"), ["changed"] = File("2"), ["folder now"] = Folder, ["new"] = File("1") })
        {
            listing.Add(new ServerEntry(path, entry.Kind, entry.Tag));
        }

        listing.ReadChanges().Should().BeEquivalentTo([new ListedChange("changed", File("1"), File("2")), new ListedChange("folder now", File("1"), Folder), new ListedChange("gone", File("1"), null)]);
        listing.Find("new").Should().Be(File("1"));
        listing.Find("gone").Should().BeNull();
    }

    // A cut in the middle of a listing must leave no trace: the next one begins again.
    [Fact]
    public void BeginListing_AfterOneThatWasCut_BeginsEmpty()
    {
        using var fixture = new EngineFixture();
        using (var cut = fixture.Database.BeginListing())
        {
            Enumerable.Range(0, 1200).ToList().ForEach(number => cut.Add(new ServerEntry(number.ToString(System.Globalization.CultureInfo.InvariantCulture), EntryKind.File, "1")));
        }

        fixture.Database.Replace(new(StringComparer.Ordinal) { ["a"] = File("1") }, "1", DateTimeOffset.UnixEpoch);

        fixture.Database.ReadRemote().Keys.Should().Equal("a");
    }

    // What is gone or older on the server loses its agreement. An entry forgotten there would be deleted on the computer, so
    // the answer of the database is compared with the one made from whole lists.
    [Fact]
    public void ReadChanges_OnRandomStates_FindsTheSameAsWholeLists()
    {
        using var fixture = new EngineFixture();
        var random = new Random(20270101);
        for (var round = 0; round < 300; round++)
        {
            var (known, now, agreed) = (Draw(random), Draw(random), Draw(random));
            fixture.Agree(agreed.ToDictionary(entry => entry.Key, entry => new AgreedEntry(entry.Value.Kind, "1-1", entry.Value.Tag), StringComparer.Ordinal));
            fixture.Database.Replace(known, "1", DateTimeOffset.UnixEpoch);
            using var listing = fixture.Database.BeginListing();
            foreach (var (path, entry) in now)
            {
                listing.Add(new ServerEntry(path, entry.Kind, entry.Tag));
            }

            listing.ReadChanges().Select(change => change.Path).Should().BeEquivalentTo(known.Where(entry => now.GetValueOrDefault(entry.Key) != entry.Value).Select(entry => entry.Key));
            listing.FindNotAsAgreed().Should().BeEquivalentTo(agreed.Where(entry => now.GetValueOrDefault(entry.Key) != entry.Value).Select(entry => entry.Key));
            fixture.Database.ReplaceRemote(listing, "2", DateTimeOffset.UnixEpoch, []);
            fixture.Database.ReadRemote().Should().BeEquivalentTo(now);
        }
    }

    // Left open, the transaction of the failed write made all the rounds that followed fail, until the program was started again.
    [Fact]
    public void Add_WhenTheDiskIsFull_LeavesTheDatabaseUsable()
    {
        using var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using (var limit = connection.CreateCommand())
        {
            limit.CommandText = "PRAGMA temp_store = MEMORY; PRAGMA temp.max_page_count = 8";
            limit.ExecuteNonQuery();
        }

        using (var listing = new RemoteListing(connection))
        {
            listing.Invoking(each => Enumerable.Range(0, 2000).ToList().ForEach(number => each.Add(new ServerEntry($"a long name to fill the disk {number}", EntryKind.File, "1")))).Should().Throw<SqliteException>();
        }

        connection.Invoking(each => each.BeginTransaction().Dispose()).Should().NotThrow();
    }

    private static Dictionary<string, RemoteEntry> Draw(Random random) =>
        Enumerable.Range(0, 12).Where(_ => random.Next(3) > 0).ToDictionary(number => $"entry {number}", _ => random.Next(4) == 0 ? Folder : File(random.Next(3).ToString(System.Globalization.CultureInfo.InvariantCulture)), StringComparer.Ordinal);

    private static RemoteEntry Folder => new(EntryKind.Folder, string.Empty);

    private static RemoteEntry File(string tag) => new(EntryKind.File, tag);
}

/// <summary>Shorter forms for the tests.</summary>
internal static class DatabaseListings
{
    /// <summary>Replaces what is known of the server, as a full listing does.</summary>
    public static void Replace(this SyncDatabase database, Dictionary<string, RemoteEntry> entries, string cursor, DateTimeOffset listedAt)
    {
        using var listing = database.BeginListing();
        foreach (var (path, entry) in entries)
        {
            listing.Add(new ServerEntry(path, entry.Kind, entry.Tag));
        }

        database.ReplaceRemote(listing, cursor, listedAt, []);
    }
}
