using System.Globalization;
using AwesomeAssertions;

namespace Tidhold.Sync.Tests;

/// <summary>
/// The whole engine on two real folders, with changes made at random, some of them in the middle of a transfer. What a
/// person wrote and did not replace or delete must be in both folders at the end, and nothing the engine replaced or deleted
/// may be missing from a trash.
/// </summary>
public sealed class EngineSimulationTests
{
    private static readonly string[] Paths = ["a", "b", "f/a", "f/b", "f/g/a", "g"];

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    [InlineData(8, true)]
    [InlineData(9, true)]
    [InlineData(10, true)]
    [InlineData(11, true)]
    [InlineData(12, true)]
    public async Task Rounds_AfterRandomChangesOnTwoRealFolders_LoseNothing(int seed, bool isWatched)
    {
        for (var run = 0; run < 25; run++)
        {
            var random = new Random((seed * 1000) + run);
            var server = new MemoryServer();
            using var first = new EngineFixture(server: server);
            using var second = new EngineFixture(server: server);
            using var people = new People(random, server, [first, second], isWatched);

            for (var step = 0; step < 25; step++)
            {
                await people.StepAsync();
            }

            await people.SettleAsync();
            people.FindProblem().Should().BeNull($"seed {seed}, run {run}:\n{people.History}");
        }
    }

    /// <summary>What two people do on their computers.</summary>
    /// <param name="random">Decides what happens.</param>
    /// <param name="server">The server both computers use.</param>
    /// <param name="computers">The two computers.</param>
    /// <param name="isWatched">Whether the rounds only read again the places that changed.</param>
    private sealed class People(Random random, MemoryServer server, EngineFixture[] computers, bool isWatched) : IDisposable
    {
        private readonly HashSet<string> _wanted = new(StringComparer.Ordinal);
        private readonly HashSet<string> _forsaken = new(StringComparer.Ordinal);
        private readonly HashSet<string> _written = new(StringComparer.Ordinal);
        private readonly List<string> _history = [];
        private readonly List<EngineFixture> _reopened = [];
        private readonly HashSet<EngineFixture> _watched = [];

        public string History => string.Join('\n', _history);

        public async Task StepAsync()
        {
            foreach (var computer in computers.Where(computer => isWatched && _watched.Add(computer)))
            {
                computer.Round.Changes.BeginWatch();
            }

            var number = random.Next(computers.Length);
            if (random.Next(10) == 0)
            {
                var isCut = random.Next(2) == 0;
                _history.Add($"{number} {(isCut ? "is cut" : "stops")} and starts again");
                computers[number] = computers[number].Reopen(isCut);
                _reopened.Add(computers[number]);
                return;
            }

            if (random.Next(3) > 0)
            {
                Change(number);
                return;
            }

            if (random.Next(2) == 0)
            {
                server.Meanwhile = () => Change(random.Next(computers.Length));
            }

            // Now and then the server fails on a file, or stops answering in the middle.
            server.Unreadable = random.Next(6) == 0 ? Paths[random.Next(Paths.Length)] : null;
            server.Allowed = random.Next(6) == 0 ? random.Next(2) : int.MaxValue;
            _history.Add($"round of {number}, {server.Unreadable} unreadable, {server.Allowed} requests");
            try
            {
                // As the program does: most rounds only send and receive what changed.
                if (isWatched && random.Next(3) > 0)
                {
                    _history.Add("  a direct one");
                    await computers[number].Round.RunAsync(answer: null, Rounds.RoundScope.Direct, TestContext.Current.CancellationToken);
                    return;
                }

                await computers[number].RunAsync(mayDeleteMany: true);
            }
            catch (Remote.ServerUnavailableException)
            {
                _history.Add("the server went away");
            }
            finally
            {
                server.Meanwhile = null;
                server.Unreadable = null;
                server.Allowed = int.MaxValue;
            }
        }

        public async Task SettleAsync()
        {
            for (var turn = 0; turn < 10; turn++)
            {
                foreach (var computer in computers)
                {
                    await computer.RunAsync(mayDeleteMany: true);
                }
            }
        }

        public void Dispose() => _reopened.ForEach(computer => computer.Dispose());

        public string? FindProblem()
        {
            var contents = computers.Select(computer => computer.Read()).ToList();
            if (!contents[0].OrderBy(file => file.Key, StringComparer.Ordinal).SequenceEqual(contents[1].OrderBy(file => file.Key, StringComparer.Ordinal)))
            {
                return $"the folders differ: {string.Join(' ', contents[0])} / {string.Join(' ', contents[1])}";
            }

            var live = contents[0].Values.ToHashSet(StringComparer.Ordinal);
            var kept = live.Concat(server.Kept).Concat(computers.SelectMany(computer => computer.Read(trash: true).Values)).ToHashSet(StringComparer.Ordinal);
            return _wanted.Where(content => !live.Contains(content)).Select(content => $"{content} is no longer in the folders").FirstOrDefault()
                ?? _written.Where(content => !kept.Contains(content) && !_forsaken.Contains(content)).Select(content => $"{content} is nowhere").FirstOrDefault();
        }

        // As the system tells of it: the entry, and the folders made or deleted with it.
        private static void Tell(EngineFixture computer, params IEnumerable<string> paths)
        {
            foreach (var path in paths)
            {
                for (var told = path; told.Length > 0; told = Local.SyncFolder.ParentOf(told))
                {
                    computer.Round.Changes.Note(told);
                }
            }
        }

        private void Change(int number)
        {
            var computer = computers[number];
            var path = Paths[random.Next(Paths.Length)];
            var full = computer.PathOf(path);
            if (random.Next(4) == 0 && File.Exists(full))
            {
                Forsake(computer, path);
                _history.Add($"{number} deletes {path}");
                File.Delete(full);
                Tell(computer, path);
                return;
            }

            var target = Paths[random.Next(Paths.Length)];
            if (random.Next(5) == 0 && File.Exists(full) && !Path.Exists(computer.PathOf(target)) && Directory.Exists(Path.GetDirectoryName(computer.PathOf(target))))
            {
                _history.Add($"{number} renames {path} to {target}");
                File.Move(full, computer.PathOf(target));
                Tell(computer, path, target);
                return;
            }

            if (random.Next(10) == 0 && Directory.Exists(computer.PathOf("f")) && !Path.Exists(computer.PathOf("h")))
            {
                _history.Add($"{number} renames f to h");
                Directory.Move(computer.PathOf("f"), computer.PathOf("h"));
                Tell(computer, "f", "h");
                return;
            }

            if (random.Next(8) == 0 && Directory.Exists(computer.PathOf("f")))
            {
                foreach (var file in computer.Read().Keys.Where(file => file.StartsWith("f/", StringComparison.Ordinal)))
                {
                    Forsake(computer, file);
                }

                _history.Add($"{number} deletes f");
                Directory.Delete(computer.PathOf("f"), recursive: true);
                Tell(computer, Paths.Where(file => file.StartsWith("f/", StringComparison.Ordinal)));
                return;
            }

            // Of growing length, so that two versions never look the same to the disk, whatever the precision of its dates.
            var content = "c" + (_written.Count + 1).ToString(CultureInfo.InvariantCulture) + new string('.', _written.Count);
            Forsake(computer, path);
            _history.Add($"{number} writes {path} = {content.TrimEnd('.')}");
            computer.Write(path, content);
            Tell(computer, path);
            _written.Add(content);
            _wanted.Add(content);
        }

        private void Forsake(EngineFixture computer, string path)
        {
            if (computer.Read().TryGetValue(path, out var content))
            {
                _wanted.Remove(content);
                _forsaken.Add(content);
            }
        }
    }
}
