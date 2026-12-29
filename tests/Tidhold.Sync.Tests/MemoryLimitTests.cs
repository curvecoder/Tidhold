using System.Globalization;
using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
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
