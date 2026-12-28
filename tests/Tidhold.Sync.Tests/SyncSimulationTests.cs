using System.Globalization;
using AwesomeAssertions;
using Tidhold.Sync.Planning;
using Xunit;

namespace Tidhold.Sync.Tests;

/// <summary>
/// Two computers and a server in memory, changed at random, with rounds cut half way and journals the server forgot. A content
/// a person wrote and did not delete or replace knowingly must still be somewhere at the end, and the three sides must agree.
/// </summary>
public sealed class SyncSimulationTests
{
    private static readonly string[] Paths = ["a", "b", "f", "f/a", "f/b", "f/g", "f/g/a"];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Rounds_AfterRandomChangesOnTwoComputers_LoseNoContentAndEndEqual(int seed)
    {
        for (var run = 0; run < 5000; run++)
        {
            var world = new World(new Random((seed * 100000) + run));
            world.RunRandomSteps(30);
            world.Settle();

            world.Problem.Should().BeNull($"seed {seed}, run {run}:\n{world.History}");
        }
    }

    private sealed class World(Random random)
    {
        private readonly Side _server = new();
        private readonly Computer[] _computers = [new("PC1"), new("PC2")];
        private readonly HashSet<string> _wanted = new(StringComparer.Ordinal);
        private readonly List<string> _history = [];
        private int _next;

        public string? Problem { get; private set; }

        public string History => string.Join('\n', _history);

        public void RunRandomSteps(int count)
        {
            for (var step = 0; step < count; step++)
            {
                var computer = _computers[random.Next(_computers.Length)];
                if (random.Next(3) == 0)
                {
                    Round(computer, cutAfter: random.Next(3) == 0 ? random.Next(4) : int.MaxValue, reset: random.Next(8) == 0);
                }
                else
                {
                    ChangeByHand(computer);
                }
            }
        }

        public void Settle()
        {
            for (var round = 0; round < 12; round++)
            {
                foreach (var computer in _computers)
                {
                    Round(computer, int.MaxValue, reset: false);
                }
            }

            var kept = _server.Files.Values.Select(file => file.Content).ToHashSet(StringComparer.Ordinal);
            var lost = _wanted.Where(content => !kept.Contains(content)).ToList();
            if (lost.Count > 0)
            {
                Problem = "lost " + string.Join(", ", lost);
            }

            foreach (var computer in _computers.Where(computer => !Describe(computer.Disk).SequenceEqual(Describe(_server), StringComparer.Ordinal)))
            {
                Problem ??= $"{computer.Name} differs: {string.Join(' ', Describe(computer.Disk))} / {string.Join(' ', Describe(_server))}";
            }
        }

        private static IEnumerable<string> Describe(Side side) =>
            side.Folders.Select(folder => folder + "/").Concat(side.Files.Select(file => $"{file.Key}={file.Value.Content}")).Order(StringComparer.Ordinal);

        // What a person does on a computer. Replacing or deleting a content one sees is the only way it stops being wanted.
        private void ChangeByHand(Computer computer)
        {
            var disk = computer.Disk;
            var path = Paths[random.Next(Paths.Length)];
            var parent = path.LastIndexOf('/') is > 0 and var end ? path[..end] : null;
            if (parent is not null && !disk.Folders.Contains(parent))
            {
                return;
            }

            if (random.Next(4) == 0)
            {
                _history.Add($"{computer.Name} deletes {path}");
                foreach (var file in disk.Files.Where(file => IsAtOrBelow(file.Key, path)).ToList())
                {
                    Forsake(computer, file.Value.Content);
                    disk.Files.Remove(file.Key);
                }

                disk.Folders.RemoveWhere(folder => IsAtOrBelow(folder, path));
                return;
            }

            if (random.Next(5) == 0 && Rename(computer, path))
            {
                return;
            }

            if (random.Next(4) == 0 && !disk.Files.ContainsKey(path))
            {
                _history.Add($"{computer.Name} makes folder {path}");
                disk.Folders.Add(path);
                return;
            }

            if (disk.Folders.Contains(path))
            {
                return;
            }

            var content = NextName("c");
            _history.Add($"{computer.Name} writes {path} = {content}");
            if (disk.Files.TryGetValue(path, out var before))
            {
                Forsake(computer, before.Content);
            }

            disk.Files[path] = new StoredFile(content, NextName("s"));
            _wanted.Add(content);
        }

        // Renames whatever stands at a path to another one of a folder that exists, when it is free.
        private bool Rename(Computer computer, string from)
        {
            var disk = computer.Disk;
            var to = Paths[random.Next(Paths.Length)];
            var parent = to.LastIndexOf('/') is > 0 and var end ? to[..end] : null;
            if ((!disk.Files.ContainsKey(from) && !disk.Folders.Contains(from))
                || disk.Files.ContainsKey(to) || disk.Folders.Contains(to) || IsAtOrBelow(to, from) || (parent is not null && !disk.Folders.Contains(parent)))
            {
                return false;
            }

            _history.Add($"{computer.Name} renames {from} to {to}");
            disk.SetAside(from, to);
            return true;
        }

        // The other computer may have the same content under another name, as the copy of a conflict: it is still not lost.
        private void Forsake(Computer computer, string content)
        {
            _history.Add($"  {computer.Name} gives up {content}");
            _wanted.Remove(content);
        }

        private void Round(Computer computer, int cutAfter, bool reset)
        {
            _history.Add($"{computer.Name} round, cut after {cutAfter}, reset {reset}");
            var snapshot = new SyncSnapshot(
                Map(computer.Disk, file => new LocalEntry(EntryKind.File, file.Version), new LocalEntry(EntryKind.Folder)),
                Map(_server, file => new RemoteEntry(EntryKind.File, file.Version), new RemoteEntry(EntryKind.Folder)),
                computer.Agreed,
                MayDeleteLocal: !reset);
            foreach (var operation in SyncPlanner.Plan(snapshot).Take(cutAfter))
            {
                _history.Add($"  {operation.Action} {operation.From} {operation.Path}");
                Run(computer, operation);
            }
        }

        private void Run(Computer computer, SyncOperation operation)
        {
            var (disk, path) = (computer.Disk, operation.Path);
            switch (operation.Action)
            {
                case SyncAction.Forget:
                    computer.Agreed.Remove(path);
                    break;
                case SyncAction.Agree or SyncAction.CreateLocalFolder or SyncAction.CreateRemoteFolder:
                    disk.Folders.Add(path);
                    _server.Folders.Add(path);
                    computer.Agreed[path] = new AgreedEntry(EntryKind.Folder);
                    break;
                case SyncAction.Upload:
                    _server.Files[path] = new StoredFile(disk.Files[path].Content, NextName("t"));
                    AgreeOnFile(computer, path);
                    break;
                case SyncAction.Download:
                    disk.Files[path] = new StoredFile(_server.Files[path].Content, NextName("s"));
                    AgreeOnFile(computer, path);
                    break;
                case SyncAction.MoveRemote:
                    _server.SetAside(operation.From, path);
                    foreach (var (moved, entry) in computer.Agreed.Where(agreed => IsAtOrBelow(agreed.Key, operation.From)).ToList())
                    {
                        computer.Agreed.Remove(moved);
                        computer.Agreed[path + moved[operation.From.Length..]] = entry;
                    }

                    break;
                case SyncAction.MoveLocal:
                    disk.SetAside(operation.From, path);
                    foreach (var (moved, entry) in computer.Agreed.Where(agreed => IsAtOrBelow(agreed.Key, operation.From)).ToList())
                    {
                        computer.Agreed.Remove(moved);
                        computer.Agreed[path + moved[operation.From.Length..]] = entry;
                    }

                    break;
                case SyncAction.DeleteLocal:
                    disk.Remove(path);
                    computer.Agreed.Remove(path);
                    break;
                case SyncAction.DeleteRemote:
                    _server.Remove(path);
                    computer.Agreed.Remove(path);
                    break;
                case SyncAction.Reconcile when Same(disk.Files[path].Content, _server.Files[path].Content):
                    AgreeOnFile(computer, path);
                    break;
                default:
                    disk.SetAside(path, $"{path} (conflict {NextName(computer.Name)})");
                    foreach (var agreed in computer.Agreed.Keys.Where(agreed => IsAtOrBelow(agreed, path)).ToList())
                    {
                        computer.Agreed.Remove(agreed);
                    }

                    break;
            }
        }

        private void AgreeOnFile(Computer computer, string path) =>
            computer.Agreed[path] = new AgreedEntry(EntryKind.File, computer.Disk.Files[path].Version, _server.Files[path].Version);

        private string NextName(string prefix) => prefix + (++_next).ToString(CultureInfo.InvariantCulture);

        private static Dictionary<string, T> Map<T>(Side side, Func<StoredFile, T> describe, T folder)
        {
            var map = side.Files.ToDictionary(file => file.Key, file => describe(file.Value), StringComparer.Ordinal);
            foreach (var path in side.Folders)
            {
                map.Add(path, folder);
            }

            return map;
        }
    }

    private static bool IsAtOrBelow(string path, string top) => Same(path, top) || path.StartsWith(top + "/", StringComparison.Ordinal);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.Ordinal);

    private sealed record StoredFile(string Content, string Version);

    private sealed class Computer(string name)
    {
        public string Name => name;

        public Side Disk { get; } = new();

        public Dictionary<string, AgreedEntry> Agreed { get; } = new(StringComparer.Ordinal);
    }

    private sealed class Side
    {
        public Dictionary<string, StoredFile> Files { get; } = new(StringComparer.Ordinal);

        public HashSet<string> Folders { get; } = new(StringComparer.Ordinal);

        // As a disk does: a folder that still holds something is refused.
        public void Remove(string path)
        {
            if (Folders.Concat(Files.Keys).Any(other => other.StartsWith(path + "/", StringComparison.Ordinal)))
            {
                throw new InvalidOperationException($"{path} is not empty.");
            }

            Files.Remove(path);
            Folders.Remove(path);
        }

        public void SetAside(string path, string name)
        {
            foreach (var file in Files.Where(file => IsAtOrBelow(file.Key, path)).ToList())
            {
                Files.Remove(file.Key);
                Files.Add(name + file.Key[path.Length..], file.Value);
            }

            foreach (var folder in Folders.Where(folder => IsAtOrBelow(folder, path)).ToList())
            {
                Folders.Remove(folder);
                Folders.Add(name + folder[path.Length..]);
            }
        }
    }
}
