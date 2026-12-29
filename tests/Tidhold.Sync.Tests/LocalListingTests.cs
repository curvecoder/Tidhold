using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.Time.Testing;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Tests;

/// <summary>What is kept of the folder between two rounds must be what a full reading would find.</summary>
public sealed class LocalListingTests : IDisposable
{
    private static readonly string[] Names = ["a", "b", "c", "d"];
    private readonly EngineFixture _fixture = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly LocalListing _listing;

    public LocalListingTests() => _listing = new LocalListing(_fixture.Folder, _fixture.Names, _clock, TimeSpan.FromHours(1));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ChangedPaths Changes { get; } = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void Refresh_WhenNothingIsWatched_ReadsTheWholeFolder()
    {
        _fixture.Write("a.txt", "one");

        Refresh().Should().BeNull();
        _listing.Held.ToEntries().Keys.Should().Equal("a.txt");
    }

    [Fact]
    public void Refresh_WhenAFileIsTold_ReadsOnlyItsFolder()
    {
        _fixture.Write("in/a.txt", "one");
        _fixture.Write("out/b.txt", "one");
        Changes.BeginWatch();
        Refresh();
        _fixture.Write("in/a.txt", "another");
        _fixture.Write("out/b.txt", "another");
        Changes.Note("in/a.txt");

        (Refresh() ?? new Dictionary<string, LocalEntry?>(StringComparer.Ordinal)).Keys.Should().Equal("in/a.txt");
    }

    [Theory]
    [InlineData(59, false)]
    [InlineData(61, true)]
    public void Refresh_OnceTheIntervalIsOver_ReadsTheWholeFolder(int minutes, bool isFull)
    {
        Changes.BeginWatch();
        Refresh();
        _fixture.Write("a.txt", "one");
        _clock.Advance(TimeSpan.FromMinutes(minutes));

        (Refresh() is null).Should().Be(isFull);
        _listing.Held.ToEntries().ContainsKey("a.txt").Should().Be(isFull);
    }

    [Fact]
    public void Refresh_WhenTheFiltersChange_ReadsTheWholeFolder()
    {
        Changes.BeginWatch();
        Refresh();
        _fixture.Folder.Filters = [new ExclusionFilter(IsFolder: true, "build")];

        Refresh().Should().BeNull();
    }

    [Fact]
    public void Refresh_WhenTooManyChangesAreTold_ReadsTheWholeFolder()
    {
        Changes.BeginWatch();
        Refresh();
        for (var number = 0; number <= 10_000; number++)
        {
            Changes.Note(number.ToString(CultureInfo.InvariantCulture));
        }

        Refresh().Should().BeNull();
    }

    // The news of the folder itself come a little later.
    [Fact]
    public void Refresh_WhenOnlyAFileOfADeletedFolderIsTold_FindsTheFolderGoneOnceItIsTold()
    {
        _fixture.Write("x/a", "one");
        Changes.BeginWatch();
        Refresh();
        Directory.Delete(_fixture.PathOf("x"), recursive: true);
        Changes.Note("x/a");
        Refresh();
        Changes.Note("x");

        Refresh();

        _listing.Held.ToEntries().Should().BeEmpty();
    }

    // Nothing tells that a folder can be read again.
    [Fact]
    public void Refresh_WhenAFolderCouldNotBeRead_TriesItAgainUntold()
    {
        _fixture.Write("x/a", "one");
        _fixture.Write("b", "one");
        Changes.BeginWatch();
        Refresh();
        Directory.Move(_fixture.PathOf("x"), _fixture.PathOf("away"));
        Changes.Note("x/a");
        Refresh();
        _listing.Held.ToEntries()["x"].Kind.Should().Be(EntryKind.Unavailable);
        Directory.Move(_fixture.PathOf("away"), _fixture.PathOf("x"));

        Refresh().Should().NotBeNull();

        _listing.Held.ToEntries().Keys.Should().BeEquivalentTo("x", "x/a", "b");
    }

    // A program may delete a folder and make it again with other files between two rounds.
    [Fact]
    public void Refresh_WhenAFolderTookTheNameOfAnother_ReadsWhatItHolds()
    {
        _fixture.Write("one/deep/a.txt", "one");
        _fixture.Write("two/deep/a.txt", "two, longer");
        Changes.BeginWatch();
        Refresh();
        Directory.Delete(_fixture.PathOf("one"), recursive: true);
        Directory.Move(_fixture.PathOf("two"), _fixture.PathOf("one"));
        Changes.Note("one");
        Changes.Note("two");

        Refresh().Should().NotBeNull();
        _listing.Held.ToEntries().Should().BeEquivalentTo(Scan());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Refresh_AfterRandomChanges_HoldsWhatAFullReadingFinds(int seed)
    {
        var random = new Random(seed);
        Changes.BeginWatch();
        Refresh();
        for (var round = 0; round < 150; round++)
        {
            for (var change = random.Next(6); change > 0; change--)
            {
                Change(random);
            }

            var before = _listing.Held.ToEntries();
            var told = Refresh();

            var now = Scan();
            told.Should().NotBeNull();
            _listing.Held.ToEntries().Should().Equal(now);
            before.Keys.Union(now.Keys, StringComparer.Ordinal).Where(path => before.GetValueOrDefault(path) != now.GetValueOrDefault(path)).Should().BeSubsetOf(told?.Keys);
        }
    }

    // Only the entry itself is told of, as Windows does for a folder that is moved with all it holds.
    private void Change(Random random)
    {
        var path = string.Join('/', Enumerable.Range(0, random.Next(1, 5)).Select(_ => Names[random.Next(Names.Length)]));
        var full = _fixture.PathOf(path);
        var target = string.Join('/', Enumerable.Range(0, random.Next(1, 4)).Select(_ => Names[random.Next(Names.Length)]));
        var parent = Path.GetDirectoryName(_fixture.PathOf(target));
        switch (random.Next(4))
        {
            case 0 when Directory.Exists(full):
                Directory.Delete(full, recursive: true);
                break;
            case 0 or 1 when File.Exists(full):
                File.Delete(full);
                break;
            case 1 when Directory.Exists(full) && Directory.Exists(parent) && !Path.Exists(_fixture.PathOf(target)) && !(target + "/").StartsWith(path + "/", StringComparison.Ordinal):
                Directory.Move(full, _fixture.PathOf(target));
                Changes.Note(target);
                break;
            case > 1 when !Directory.Exists(full) && !IsBelowAFile(path):
                foreach (var above in Above(path).Where(above => !Directory.Exists(_fixture.PathOf(above))))
                {
                    Changes.Note(above);
                }

                _fixture.Write(path, new string('x', random.Next(1, 5000)));
                break;
            default:
                return;
        }

        Changes.Note(path);
    }

    private bool IsBelowAFile(string path) => Above(path).Any(above => File.Exists(_fixture.PathOf(above)));

    private static IEnumerable<string> Above(string path)
    {
        for (var above = SyncFolder.ParentOf(path); above.Length > 0; above = SyncFolder.ParentOf(above))
        {
            yield return above;
        }
    }

    private IReadOnlyDictionary<string, LocalEntry?>? Refresh() => _listing.Refresh(Changes, mustReadAll: false, _fixture.Folder.ReadOtherDisks(), Token);

    private Dictionary<string, LocalEntry> Scan() => LocalScanner.Scan(_fixture.Folder, _fixture.Names, _fixture.Folder.ReadOtherDisks(), Token);
}
