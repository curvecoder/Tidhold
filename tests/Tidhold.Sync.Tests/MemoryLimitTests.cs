using System.Globalization;
using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Tests;

/// <summary>
/// The memory of Tidhold Sync must hardly grow with the number of files (ADR 0074). These limits fail as soon as a list of
/// all the files comes back.
/// </summary>
public sealed class MemoryLimitTests
{
    private const int Folders = 5000;
    private const int FilesPerFolder = 10;
    private const int Entries = Folders * (FilesPerFolder + 1);
    private const long MostBytesPerEntry = 64;
    private const int Listed = 3000;
    private const int Tops = 10;

    [Fact]
    public void HeldFolders_WithManyFiles_KeepsFewBytesForEach()
    {
        var held = MakeFolder();

        held.Paths.Should().HaveCount(Folders + 1);
        (held.Bytes / Entries).Should().BeLessThan(MostBytesPerEntry);
    }

    [Fact]
    public async Task ReadAsync_WhenBothSidesAreTheSame_HoldsNoEntry()
    {
        using var fixture = new EngineFixture();
        var held = MakeFolder();
        fixture.Agree(held.ToEntries().ToDictionary(entry => entry.Key, entry => new AgreedEntry(entry.Value.Kind, entry.Value.Stamp, "t" + entry.Value.Stamp), StringComparer.Ordinal));
        var reader = new SidesReader(fixture.Folder, fixture.Names, fixture.Database, () => { });

        var sides = await reader.ReadAsync(held, new HashSet<string>(StringComparer.Ordinal), isReadOnly: false, TestContext.Current.CancellationToken);

        (sides.Snapshot.Local.Count, sides.Snapshot.Remote.Count, sides.Snapshot.Agreed.Count).Should().Be((0, 0, 0));
        (sides.AgreedEntries, sides.AgreedFiles).Should().Be((Entries, Folders * FilesPerFolder));
    }

    // Once a day, and when a folder is linked, the server lists all it holds. Held whole, the list took more memory than all
    // the rest of the application, which .NET then kept.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_WhenTheServerListsEverything_DoesNotHoldTheList(bool isKnown)
    {
        using var fixture = new EngineFixture(settings: new SyncSettings { SettleTime = TimeSpan.Zero, FullListingInterval = TimeSpan.Zero, RoundInterval = TimeSpan.Zero });
        for (var number = 0; number < Listed; number++)
        {
            fixture.Server.Put(string.Create(CultureInfo.InvariantCulture, $"{NameOf(number % Tops)}/{number}.jpg"), "content");
        }

        if (isKnown)
        {
            fixture.Server.IsExact = true;
            fixture.Database.Replace(new(StringComparer.Ordinal), "0", DateTimeOffset.UnixEpoch);
        }

        // What follows is not the matter: to receive all the files would only take long.
        var held = 0;
        fixture.Server.AfterListing = () =>
        {
            WaitForCollections();
            held = fixture.Server.Listed.Count(path => path.IsAlive);
            throw new ServerUnavailableException(ServerProblem.Unreachable, "Enough was seen.");
        };

        await fixture.Awaiting(each => each.RunAsync()).Should().ThrowAsync<ServerUnavailableException>();

        fixture.Server.Listed.Should().HaveCount(Listed + Tops);
        held.Should().BeLessThan(Listed / 2, "they are written as they come");
    }

    // Large blocks are given back by full collections only, so making some brings them.
    private static void WaitForCollections()
    {
        const int Needed = 3;
        var before = GC.CollectionCount(GC.MaxGeneration);
        while (GC.CollectionCount(GC.MaxGeneration) < before + Needed)
        {
            GC.KeepAlive(new byte[1024 * 1024]);
        }
    }

    private static HeldFolders MakeFolder()
    {
        var held = new HeldFolders();
        held.Set(string.Empty, Enumerable.Range(0, Folders).Select(folder => KeyValuePair.Create(NameOf(folder), new LocalEntry(EntryKind.Folder))));
        for (var folder = 0; folder < Folders; folder++)
        {
            var top = NameOf(folder);
            held.Set(top, Enumerable.Range(0, FilesPerFolder).Select(file => KeyValuePair.Create($"{top}/a file of the family {file}.jpg", new LocalEntry(EntryKind.File, "1048576-638000000000000000"))));
        }

        return held;
    }

    private static string NameOf(int folder) => "holidays " + folder.ToString("D6", CultureInfo.InvariantCulture);
}
