using System.Globalization;
using AwesomeAssertions;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Rounds;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Tests;

/// <summary>
/// A comparison that holds only the differences must decide exactly what one that holds everything decides (ADR 0074). The
/// second is the reference: both work here on the same three states, made at random.
/// </summary>
public sealed class SidesReaderTests
{
    private const int Runs = 3000;
    private const int Workers = 8;

    private static readonly string[] Paths =
    [
        "a", "A", "b", "c", "f", "F", "f-x", "f/a", "f/A", "F/a", "f/b", "f/g", "f/g/a", "f/g/b", "f/G", "h", "h/a", "h/b", "h/g", "h/g/a", "h/g/b",
        "k", "k/f", "k/f/a", "k/f/b", "k/f/g", "k/f/g/a", "a (conflict PC 2026-01-02 03-04-05)", "f/a (conflict PC 2026-01-02 03-04-05)", "x?y", "x?y/a", ".tidhold-sync", "f/NUL", "f-x/a", "f (conflict PC 2026-01-02 03-04-05)", "f (conflict PC 2026-01-02 03-04-05)/a", ".Trash-1000", ".Trash-1000/a", ".trash-1000/a", "Ａ", "é", "É", "é/a", "😀", "f/😀",
    ];

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    [InlineData(5, false)]
    [InlineData(6, false)]
    public void ReadDifferences_OnRandomStates_DecidesTheSameAsTheWholeComparison(int seed, bool isWindows) =>
        CompareBoth(seed, isWindows, State.Make, Runs * 2 / 3);

    // The choices of the user are always there, and most name nothing that exists: a folder that is gone is then seldom one that
    // has a new name.
    [Theory]
    [InlineData(7, true)]
    [InlineData(8, false)]
    public void ReadDifferences_OnRandomStatesWithChoices_DecidesTheSameAsTheWholeComparison(int seed, bool isWindows) =>
        CompareBoth(seed, isWindows, State.MakeWithChoices, Runs / 4);

    private static void CompareBoth(int seed, bool isWindows, Func<Random, State> make, int fewest)
    {
        var read = 0;
        Parallel.For(0, Workers, worker =>
        {
            using var place = new Place(isWindows);
            for (var run = worker; run < Runs; run += Workers)
            {
                var state = make(new Random((seed * 1000000) + run));
                var whole = place.Decide(state, isWhole: true);
                if (place.Decide(state, isWhole: false) is { } light)
                {
                    Interlocked.Increment(ref read);
                    light.Should().Be(whole, $"seed {seed}, run {run}:\n{state}");
                }
            }
        });

        read.Should().BeGreaterThan(fewest, "a comparison that always gives up would prove nothing");
    }

    /// <summary>A folder was renamed while eight files with the same name and version are the same on both sides, and a name in another case brings them back.</summary>
    [Fact]
    public void ReadDifferences_WhenManyFilesLookLikeTheOneThatMoved_StillFollowsTheChoiceOfTheUser()
    {
        var others = Enumerable.Range(1, 8).ToList();
        var agreed = MakeAgreed(["proj", .. others.Select(number => $"d{number}")], ["proj/a.txt", .. others.Select(number => $"d{number}/a.txt")]);
        var state = State.Of(agreed, ["proj/secret"]);
        state.Local.Remove("proj/a.txt");
        state.Local["other"] = new LocalEntry(EntryKind.Folder);
        state.Local["other/a.txt"] = new LocalEntry(EntryKind.File, "1");
        state.Local["other/secret"] = new LocalEntry(EntryKind.Folder);
        state.Local["other/secret/key.txt"] = new LocalEntry(EntryKind.File, "2");
        foreach (var number in others)
        {
            state.Remote[$"d{number}/A.txt"] = new RemoteEntry(EntryKind.File, "t2");
        }

        ShouldDecideTheSame(state);
    }

    [Fact]
    public void ReadDifferences_WhenBothSidesDeletedWhatIsLeftOut_DoesNotHoldItsFolder()
    {
        var state = State.Of(MakeAgreed(["f", "f/secret"], ["f/secret/a.txt"]), []) with { Filters = [new ExclusionFilter(IsFolder: true, "secret")] };
        state.Local.Remove("f/secret");
        state.Local.Remove("f/secret/a.txt");
        state.Remote.Clear();
        state.Remote["f"] = new RemoteEntry(EntryKind.File, "t2");

        ShouldDecideTheSame(state);
    }

    [Fact]
    public void ReadDifferences_WhenAFolderMovedIntoOneLeftOut_StillFollowsTheChoiceOfTheUser()
    {
        var state = State.Of(MakeAgreed(["proj"], ["proj/a.txt"]), ["proj/secret"]) with { Filters = [new ExclusionFilter(IsFolder: true, "L")] };
        state.Remote.Remove("proj/a.txt");
        state.Remote["L"] = new RemoteEntry(EntryKind.Folder);
        state.Remote["L/proj"] = new RemoteEntry(EntryKind.Folder);
        state.Remote["L/proj/a.txt"] = new RemoteEntry(EntryKind.File, "t1");

        ShouldDecideTheSame(state);
    }

    // Seen on a real folder: thousands of files had been moved to another disk, and a filter named a path in one of the folders
    // that left. Everything was held each time, for a folder that had no new name at all.
    [Theory]
    [InlineData("gone/deep/secret", "")]
    [InlineData("", "gone/deep/secret")]
    [InlineData("stays/secret", "stays/other")]
    public void ReadDifferences_WhenAFolderIsGoneForGood_HoldsOnlyWhatIsGone(string excluded, string filter)
    {
        var state = State.Of(MakeAgreed(["gone", "gone/deep", "stays"], ["gone/deep/a.txt", "stays/b.txt"]), excluded.Length == 0 ? [] : [excluded]) with
        {
            Filters = filter.Length == 0 ? [] : [new ExclusionFilter(IsFolder: true, filter)],
        };
        foreach (var path in state.Local.Keys.Where(path => path.StartsWith("gone", StringComparison.Ordinal)).ToList())
        {
            state.Local.Remove(path);
        }

        using var place = new Place(isWindows: true);

        place.Decide(state, isWhole: false).Should().NotBeNull("nothing has a new name").And.Be(place.Decide(state, isWhole: true));
    }

    [Fact]
    public void ReadDifferences_WhenAFolderWithoutAnyChoiceIsRenamed_DoesNotHoldEverything()
    {
        var state = State.Of(MakeAgreed(["old", "stays"], ["old/a.txt", "stays/b.txt"]), ["stays/secret"]);
        state.Local.Remove("old");
        state.Local.Remove("old/a.txt");
        state.Local["new"] = new LocalEntry(EntryKind.Folder);
        state.Local["new/a.txt"] = new LocalEntry(EntryKind.File, "1");
        using var place = new Place(isWindows: true);

        place.Decide(state, isWhole: false).Should().NotBeNull("the choice is elsewhere").And.Be(place.Decide(state, isWhole: true));
    }

    // The new place of the choice is itself in a folder that is left out, whose entries are not held.
    [Fact]
    public void ReadDifferences_WhenTheChoiceReappearsInAFolderLeftOut_DecidesTheSame()
    {
        var state = State.Of(MakeAgreed(["proj"], []), ["proj/secret"]) with { Filters = [new ExclusionFilter(IsFolder: true, "L")] };
        state.Remote.Remove("proj");
        state.Remote["L"] = new RemoteEntry(EntryKind.Folder);
        state.Remote["L/proj"] = new RemoteEntry(EntryKind.Folder);
        state.Remote["L/proj/secret"] = new RemoteEntry(EntryKind.Folder);

        ShouldDecideTheSame(state);
    }

    // The files that stayed in "a" are not held, so that "a" itself seems to have moved to the top.
    [Fact]
    public void ReadDifferences_WhenAFolderMovesToTheTopUnderAPattern_StillFollowsTheChoiceOfTheUser()
    {
        var state = State.Of(MakeAgreed(["a", "a/sub"], ["a/f2.txt", "a/f3.txt", "a/sub/f1.txt"]), []) with { Filters = [new ExclusionFilter(IsFolder: true, "*/sub/secret")] };
        state.Local.Remove("a/sub/f1.txt");
        state.Local["sub"] = new LocalEntry(EntryKind.Folder);
        state.Local["sub/f1.txt"] = new LocalEntry(EntryKind.File, "1");
        state.Local["sub/secret"] = new LocalEntry(EntryKind.Folder);
        state.Local["sub/secret/key.txt"] = new LocalEntry(EntryKind.File, "9");

        ShouldDecideTheSame(state);
    }

    // Nothing has the name of the choice yet: a file made there tomorrow must be left out all the same.
    [Fact]
    public void ReadDifferences_WhenAFolderMovesToTheTopUnderAPatternOfFiles_FollowsItBeforeAnyMatches()
    {
        var state = State.Of(MakeAgreed(["Top", "Top/Sub"], ["Top/keep1.txt", "Top/keep2.txt", "Top/keep3.txt", "Top/Sub/doc.txt"]), []) with { Filters = [new ExclusionFilter(IsFolder: false, "*/Sub/*.tmp")] };
        state.Local.Remove("Top/Sub");
        state.Local.Remove("Top/Sub/doc.txt");
        state.Local["Sub"] = new LocalEntry(EntryKind.Folder);
        state.Local["Sub/doc.txt"] = new LocalEntry(EntryKind.File, "4");
        state.Agreed["Top/Sub/doc.txt"] = new AgreedEntry(EntryKind.File, "4", "t1");

        ShouldDecideTheSame(state);
    }

    // To read only, a file of the computer takes the case the server gives its name.
    [Fact]
    public void ReadDifferences_WhenAFileMovedIntoAFolderLeftOutInAnotherCase_DecidesTheSame()
    {
        var state = State.Of(MakeAgreed(["proj"], ["proj/A.txt"]), []) with { Filters = [new ExclusionFilter(IsFolder: true, "L"), new ExclusionFilter(IsFolder: true, "proj/secret")], IsReadOnly = true };
        state.Local.Clear();
        foreach (var path in new[] { "L", "L/sub" })
        {
            state.Local[path] = new LocalEntry(EntryKind.Folder);
            state.Remote[path] = new RemoteEntry(EntryKind.Folder);
        }

        state.Local["L/sub/a.txt"] = new LocalEntry(EntryKind.File, "1");
        state.Remote["L/sub/A.txt"] = new RemoteEntry(EntryKind.File, "t2");

        ShouldDecideTheSame(state);
    }

    [Fact]
    public void ReadDifferences_WhenAChoiceIsBelowWhatWasAFile_DecidesTheSame()
    {
        var state = State.Of(MakeAgreed(["x"], ["proj"]), ["proj/secret"]) with { Filters = [new ExclusionFilter(IsFolder: true, "other")] };
        state.Local.Clear();
        state.Local["other"] = new LocalEntry(EntryKind.Folder);

        ShouldDecideTheSame(state, onDisk: "other/secret");
    }

    private static Dictionary<string, AgreedEntry> MakeAgreed(IEnumerable<string> folders, IEnumerable<string> files) =>
        folders.Select(path => KeyValuePair.Create(path, new AgreedEntry(EntryKind.Folder))).Concat(files.Select(path => KeyValuePair.Create(path, new AgreedEntry(EntryKind.File, "1", "t1"))))
            .ToDictionary(StringComparer.Ordinal);

    // Without an answer, the round reads everything, which is always right.
    private static void ShouldDecideTheSame(State state, string? onDisk = null)
    {
        using var place = new Place(isWindows: true);
        place.MakeFolder(onDisk);
        var whole = place.Decide(state, isWhole: true);

        (place.Decide(state, isWhole: false) ?? whole).Should().Be(whole);
    }

    /// <summary>The three states of a folder, with the choices of the user.</summary>
    private sealed record State(
        Dictionary<string, LocalEntry> Local,
        Dictionary<string, RemoteEntry> Remote,
        Dictionary<string, AgreedEntry> Agreed,
        IReadOnlyList<string> Excluded,
        IReadOnlyList<ExclusionFilter> Filters,
        IReadOnlyList<string> Files,
        IReadOnlyList<string> Disks,
        bool IsReadOnly,
        bool WasCut,
        bool IsWholeDisk)
    {
        /// <summary>A state where nothing changed since both sides agreed.</summary>
        public static State Of(Dictionary<string, AgreedEntry> agreed, IReadOnlyList<string> excluded) => new(
            agreed.ToDictionary(entry => entry.Key, entry => new LocalEntry(entry.Value.Kind, entry.Value.Stamp), StringComparer.Ordinal),
            agreed.ToDictionary(entry => entry.Key, entry => new RemoteEntry(entry.Value.Kind, entry.Value.Tag), StringComparer.Ordinal),
            agreed,
            excluded,
            Filters: [],
            Files: [],
            Disks: [],
            IsReadOnly: false,
            WasCut: false,
            IsWholeDisk: false);

        public static State Make(Random random) => Make(random, versions: 4) with
        {
            Excluded = Pick(random, 5, "f/g", "h", "f/a", "k/f/g"),
            Filters = Pick(random, 5, new ExclusionFilter(IsFolder: false, "b"), new ExclusionFilter(IsFolder: true, "g"), new ExclusionFilter(IsFolder: false, "f/a"), new ExclusionFilter(IsFolder: true, "*/g")),
        };

        /// <summary>A state where two files seldom look alike, and where the user always left something out.</summary>
        public static State MakeWithChoices(Random random) => Make(random, versions: 400) with
        {
            Excluded = Pick(random, 1, "f/g", "h/q", "k/f/q", "k/b", "é/z", "h/g/b"),
            Filters = Pick(random, 2, new ExclusionFilter(IsFolder: false, "f/b"), new ExclusionFilter(IsFolder: true, "k/f/q*"), new ExclusionFilter(IsFolder: false, "h/w"), new ExclusionFilter(IsFolder: true, "*/g"), new ExclusionFilter(IsFolder: true, "h")),
        };

        private static State Make(Random random, int versions)
        {
            var agreed = new Dictionary<string, AgreedEntry>(StringComparer.Ordinal);
            foreach (var path in Paths.Where(_ => random.Next(10) < 7))
            {
                var isFolder = Paths.Any(other => other.StartsWith(path + "/", StringComparison.Ordinal)) && random.Next(12) > 0;
                var version = random.Next(versions).ToString(CultureInfo.InvariantCulture);
                agreed[path] = isFolder ? new AgreedEntry(EntryKind.Folder) : new AgreedEntry(EntryKind.File, version, "t" + version);
            }

            // From nothing changed to nearly everything.
            var changes = random.Next(6);
            var local = agreed.ToDictionary(entry => entry.Key, entry => new LocalEntry(entry.Value.Kind, entry.Value.Stamp), StringComparer.Ordinal);
            var remote = agreed.ToDictionary(entry => entry.Key, entry => new RemoteEntry(entry.Value.Kind, entry.Value.Tag), StringComparer.Ordinal);
            for (var change = 0; change < changes; change++)
            {
                Change(random, local, () => MakeEntry(random, versions, (kind, version) => new LocalEntry(kind, version)));
                Change(random, remote, () => MakeEntry(random, versions, (kind, version) => new RemoteEntry(kind, version.Length == 0 ? version : "t" + version)));
            }

            // Now and then, both sides lost the same folder.
            var lost = random.Next(6) == 0 ? Paths[random.Next(Paths.Length)] : null;
            foreach (var path in agreed.Keys.Where(path => lost is not null && path.StartsWith(lost, StringComparison.Ordinal)))
            {
                local.Remove(path);
                remote.Remove(path);
            }

            return new State(
                local,
                remote,
                agreed,
                Excluded: [],
                Filters: [],
                Files: Pick(random, 20, "a", "c", "F"),
                Disks: Pick(random, 12, "h", "f/g"),
                IsReadOnly: random.Next(6) == 0,
                WasCut: random.Next(6) == 0,
                IsWholeDisk: random.Next(12) == 0);
        }

        public override string ToString() => string.Join(
            '\n',
            Local.Keys.Union(Remote.Keys, StringComparer.Ordinal).Union(Agreed.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(path => $"{path}: {Local.GetValueOrDefault(path)} | {Remote.GetValueOrDefault(path)} | {Agreed.GetValueOrDefault(path)}")
                .Append($"excluded {string.Join(',', Excluded)}, filters {string.Join(',', Filters)}, files {string.Join(',', Files)}, disks {string.Join(',', Disks)}, read only {IsReadOnly}, cut {WasCut}, whole disk {IsWholeDisk}"));

        private static IReadOnlyList<T> Pick<T>(Random random, int oneIn, params T[] choices) => random.Next(oneIn) == 0 ? [.. choices.Where(_ => random.Next(choices.Length) < 2)] : [];

        private static T MakeEntry<T>(Random random, int versions, Func<EntryKind, string, T> make) => random.Next(8) switch
        {
            0 => make(EntryKind.Unavailable, string.Empty),
            1 or 2 => make(EntryKind.Folder, string.Empty),
            _ => make(EntryKind.File, random.Next(versions).ToString(CultureInfo.InvariantCulture)),
        };

        // One entry, or a folder with all it holds: renamed, deleted or copied.
        private static void Change<T>(Random random, Dictionary<string, T> side, Func<T> make)
        {
            var path = Paths[random.Next(Paths.Length)];
            var below = side.Where(entry => string.Equals(entry.Key, path, StringComparison.Ordinal) || entry.Key.StartsWith(path + "/", StringComparison.Ordinal)).ToList();
            var action = random.Next(5);
            if (action == 0)
            {
                side[path] = make();
                return;
            }

            if (action == 1)
            {
                side.Remove(path);
                return;
            }

            foreach (var entry in action == 4 ? [] : below)
            {
                side.Remove(entry.Key);
            }

            var target = Paths[random.Next(Paths.Length)];
            foreach (var entry in action == 2 ? [] : below)
            {
                side[target + entry.Key[path.Length..]] = entry.Value;
            }
        }
    }

    private sealed class Place(bool isWindows) : IDisposable
    {
        private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-sync-tests-");
        private SyncDatabase? _database;

        /// <summary>Makes a folder the comparison can only see by asking the disk.</summary>
        public void MakeFolder(string? path)
        {
            if (path is not null)
            {
                _place.CreateSubdirectory(path);
            }
        }

        /// <summary>All that a round takes from a comparison, as one text.</summary>
        public string? Decide(State state, bool isWhole)
        {
            var names = new LocalNames(isWindows, ["*-x"]);
            var folder = new SyncFolder(_place.FullName, names, TimeProvider.System, () => state.IsWholeDisk ? [_place.FullName] : []) { Excluded = state.Excluded, Filters = state.Filters, Files = state.Files };
            var database = _database ??= new SyncDatabase(Path.Combine(_place.FullName, "state", "sync.db"));
            StateFiller.Fill(Path.Combine(_place.FullName, "state", "sync.db"), state.Agreed, state.Remote);
            database.NoteReadOnly(state.IsReadOnly);
            database.EndAccident();
            if (state.WasCut)
            {
                database.NoteCut();
            }

            var held = new HeldFolders();
            held.Set(string.Empty, []);
            foreach (var entries in state.Local.GroupBy(entry => SyncFolder.ParentOf(entry.Key), StringComparer.Ordinal))
            {
                held.Set(entries.Key, entries);
            }

            var disks = state.Disks.Select(disk => Path.Combine(_place.FullName, disk.Replace('/', Path.DirectorySeparatorChar))).ToHashSet(StringComparer.Ordinal);
            var reader = new SidesReader(folder, names, database, () => { });
            var sides = isWhole
                ? reader.ReadWholeAsync(held, disks, state.IsReadOnly, TestContext.Current.CancellationToken).GetAwaiter().GetResult()
                : reader.ReadDifferences(held, disks, state.IsReadOnly, TestContext.Current.CancellationToken);
            return sides is null ? null : Tell(sides, folder, database, NewChoices(state, folder));
        }

        public void Dispose()
        {
            _database?.Dispose();
            _place.Delete(recursive: true);
        }

        private static string NewChoices(State state, SyncFolder folder) => string.Join(
            ',',
            folder.Filters.Skip(state.Filters.Count).Select(filter => filter.Pattern).Concat(folder.Excluded.Skip(state.Excluded.Count)).Order(StringComparer.Ordinal));

        private static string Tell(ComparedSides sides, SyncFolder folder, SyncDatabase database, string newChoices)
        {
            var plan = SyncPlanner.Plan(sides.Snapshot);
            var deletions = plan.Where(SyncPlanner.IsDeletion).ToList();
            var unavailable = sides.Snapshot.Local.Where(entry => entry.Value.Kind == EntryKind.Unavailable).Select(entry => entry.Key)
                .Concat(sides.Snapshot.Remote.Where(entry => entry.Value.Kind == EntryKind.Unavailable).Select(entry => entry.Key))
                .Where(path => !folder.IsKeptOut(path, EntryKind.Unavailable)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
            var pending = new[] { 0, 1, 3 }.Select(most => PendingDeletions.Of(deletions, sides.Snapshot, folder, most)).Select(found => $"{found.Count} {found.LostInTidhold} {found.CanLeaveOut} {string.Join(',', found.Places)}");
            return string.Join(
                '\n',
                [
                    .. plan.Select(operation => operation.ToString()),
                    .. pending,
                    $"unavailable {string.Join(',', unavailable)}",
                    $"held folders {string.Join(',', SyncPlanner.FindHeldFolders(sides.Snapshot).Order(StringComparer.Ordinal))}",
                    $"conflicts {string.Join(',', sides.Conflicts)}",
                    $"agreed {sides.AgreedEntries} {sides.AgreedFiles}, kept {string.Join(',', database.ReadAgreed().Keys.Order(StringComparer.Ordinal))}",
                    $"cut {database.WasCutShort}, read only {database.WasReadOnly}",
                    $"left out from now on {newChoices}",
                ]);
        }
    }
}
