namespace Tidhold.Server.Files;

/// <summary>
/// Lets one replace of a file at a time move its current content aside: two replaces of the same file at once would
/// otherwise see the path empty in between, and the first one would write over the second without keeping it (ADR 0028).
/// </summary>
internal sealed class FileReplaceGate
{
    private readonly Lock sync = new();
    private readonly Dictionary<(Guid Owner, string Path), Entry> entries = [];

    /// <summary>Waits until no other replace of the file runs, then holds it until the returned object is disposed.</summary>
    public async Task<IDisposable> EnterAsync(Guid ownerId, string homePath, CancellationToken cancellationToken)
    {
        // Windows names the same file in any case; Linux keeps two names that differ by case apart.
        var key = (ownerId, OperatingSystem.IsWindows() ? homePath.ToUpperInvariant() : homePath);
        Entry entry;
        lock (sync)
        {
            if (!entries.TryGetValue(key, out var found))
            {
                found = new Entry();
                entries[key] = found;
            }

            found.Users++;
            entry = found;
        }

        try
        {
            await entry.Semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The request left before its turn: it holds nothing, and the entry must not stay for it.
            Leave(key, entry);
            throw;
        }

        return new Ticket(this, key, entry);
    }

    private void Leave((Guid Owner, string Path) key, Entry entry)
    {
        lock (sync)
        {
            entry.Users--;
            if (entry.Users == 0)
            {
                entries.Remove(key);
                entry.Dispose();
            }
        }
    }

    private sealed class Entry : IDisposable
    {
        public SemaphoreSlim Semaphore { get; } = new(1, 1);

        public int Users { get; set; }

        public void Dispose() => Semaphore.Dispose();
    }

    private sealed class Ticket(FileReplaceGate gate, (Guid Owner, string Path) key, Entry entry) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 1)
            {
                return;
            }

            entry.Semaphore.Release();
            gate.Leave(key, entry);
        }
    }
}
