namespace Tidhold.Server.Files;

/// <summary>A write lock a WebDAV client holds on a file or folder of a home (ADR 0029).</summary>
/// <param name="Token">The <c>opaquelocktoken:</c> URI the client sends back to write.</param>
/// <param name="HolderId">Account that took the lock.</param>
/// <param name="OwnerId">Account whose home holds the entry.</param>
/// <param name="Path">Path of the entry in the owner's home.</param>
/// <param name="Infinite">Whether the lock covers everything below a folder.</param>
/// <param name="ExpiresAt">When the lock ends unless the client renews it.</param>
internal sealed record FileLock(string Token, Guid HolderId, Guid OwnerId, string Path, bool Infinite, DateTimeOffset ExpiresAt);

/// <summary>A lock held now, and how long it still lasts.</summary>
internal sealed record HeldFileLock(FileLock Lock, TimeSpan Remaining)
{
    /// <summary>Whether the lock covers the entry at <paramref name="path"/> of the home.</summary>
    public bool Covers(string path) => FileLockStore.Covers(Lock, path);
}

/// <summary>What a change touches, and so which locks forbid it.</summary>
internal enum FileLockScope
{
    /// <summary>The entry only: writing a file, creating an entry, or reading the right a share or link needs.</summary>
    Entry,

    /// <summary>The entry and all it holds: deleting, moving or overwriting a folder.</summary>
    EntryAndBelow,
}

/// <summary>Why a lock was not taken.</summary>
internal enum FileLockRefusal
{
    /// <summary>Another lock covers the entry, or one below it when the new lock would cover it.</summary>
    Conflict,

    /// <summary>The account holds the most locks it may.</summary>
    TooMany,
}

/// <summary>What became of a request to release a lock.</summary>
internal enum FileUnlockResult
{
    Released,

    /// <summary>No lock of this entry has this token.</summary>
    NotFound,

    /// <summary>The lock belongs to another account.</summary>
    NotHolder,
}

/// <summary>
/// The locks WebDAV clients hold, kept in memory: a restart drops them and clients take them again before they write.
/// A write is refused while another client's lock covers the entry. The holder writes by sending the token (ADR 0029).
/// </summary>
internal sealed class FileLockStore(TimeProvider clock)
{
    private const string TokenScheme = "opaquelocktoken:";

    private readonly Lock sync = new();
    private readonly List<FileLock> locks = [];

    private static StringComparison NameComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>The lock tokens a request names in its <c>If</c> header (RFC 4918 10.4), without their angle brackets.</summary>
    public static IReadOnlySet<string> SubmittedTokens(HttpRequest request)
    {
        var header = request.Headers["If"].ToString();
        var tokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var start = header.IndexOf('<', StringComparison.Ordinal);
        while (start >= 0)
        {
            var end = header.IndexOf('>', start + 1);
            if (end < 0)
            {
                break;
            }

            var inside = header[(start + 1)..end];
            if (inside.StartsWith(TokenScheme, StringComparison.OrdinalIgnoreCase))
            {
                tokens.Add(inside);
            }

            start = header.IndexOf('<', end + 1);
        }

        return tokens;
    }

    /// <summary>The locks held in the home of an account, by anyone.</summary>
    public IReadOnlyList<HeldFileLock> HeldIn(Guid ownerId)
    {
        lock (sync)
        {
            DropExpired();
            var now = clock.GetUtcNow();
            return [.. locks.Where(existing => existing.OwnerId == ownerId).Select(existing => new HeldFileLock(existing, existing.ExpiresAt - now))];
        }
    }

    /// <summary>Takes a new lock, unless another one covers the entry or the account holds the most it may.</summary>
    public (FileLock? Lock, FileLockRefusal? Refusal) Take(Guid holderId, Guid ownerId, string path, bool infinite, TimeSpan lifetime, int maximumPerAccount)
    {
        lock (sync)
        {
            DropExpired();
            if (locks.Exists(existing => existing.OwnerId == ownerId && (Covers(existing, path) || (infinite && IsBelow(existing.Path, path)))))
            {
                return (null, FileLockRefusal.Conflict);
            }

            if (locks.Count(existing => existing.HolderId == holderId) >= maximumPerAccount)
            {
                return (null, FileLockRefusal.TooMany);
            }

            var taken = new FileLock($"{TokenScheme}{Guid.NewGuid()}", holderId, ownerId, path, infinite, clock.GetUtcNow() + lifetime);
            locks.Add(taken);
            return (taken, null);
        }
    }

    /// <summary>Renews a lock of the account that covers the entry and whose token the request sends, and null when there is none.</summary>
    public FileLock? Refresh(Guid holderId, Guid ownerId, string path, IReadOnlySet<string> tokens, TimeSpan lifetime)
    {
        lock (sync)
        {
            DropExpired();
            var index = locks.FindIndex(existing => existing.HolderId == holderId && existing.OwnerId == ownerId && tokens.Contains(existing.Token) && Covers(existing, path));
            if (index < 0)
            {
                return null;
            }

            locks[index] = locks[index] with { ExpiresAt = clock.GetUtcNow() + lifetime };
            return locks[index];
        }
    }

    /// <summary>
    /// Releases the lock with this token when it covers the entry and belongs to the account, or when the account owns the
    /// entry: the owner of the files may break the lock of someone they shared them with (RFC 4918, section 6.6).
    /// </summary>
    public FileUnlockResult Release(Guid holderId, Guid ownerId, string path, string token)
    {
        lock (sync)
        {
            DropExpired();
            var found = locks.Find(existing => existing.OwnerId == ownerId && string.Equals(existing.Token, token, StringComparison.OrdinalIgnoreCase) && Covers(existing, path));
            if (found is null)
            {
                return FileUnlockResult.NotFound;
            }

            if (found.HolderId != holderId && found.OwnerId != holderId)
            {
                return FileUnlockResult.NotHolder;
            }

            locks.Remove(found);
            return FileUnlockResult.Released;
        }
    }

    /// <summary>
    /// The lock that forbids <paramref name="userId"/> to change the entry: one that covers it and, for a change of
    /// <see cref="FileLockScope.EntryAndBelow"/>, one below it, since moving or deleting a folder changes what it holds. A lock
    /// of the same account whose token the request sends does not forbid it.
    /// </summary>
    public FileLock? Blocking(Guid userId, Guid ownerId, string path, IReadOnlySet<string> tokens, FileLockScope scope)
    {
        lock (sync)
        {
            DropExpired();
            return locks.Find(existing => existing.OwnerId == ownerId
                && (Covers(existing, path) || (scope == FileLockScope.EntryAndBelow && IsBelow(existing.Path, path)))
                && !(existing.HolderId == userId && tokens.Contains(existing.Token)));
        }
    }

    /// <summary>
    /// Drops the locks other accounts hold at or below a shared folder whose rights changed or which is no longer shared: a lock
    /// must not outlive the right that took it, nor keep blocking the owner.
    /// </summary>
    public void ForgetOthers(Guid ownerId, string path)
    {
        lock (sync)
        {
            locks.RemoveAll(existing => existing.OwnerId == ownerId && existing.HolderId != ownerId && (Same(existing.Path, path) || IsBelow(existing.Path, path)));
        }
    }

    /// <summary>
    /// Drops the locks an account holds in the shares of others, once it left a group, was disabled or was deleted: it may have
    /// lost the right that took them. One that kept the right takes its lock again before it writes.
    /// </summary>
    public void ForgetInSharesOfOthers(Guid holderId)
    {
        lock (sync)
        {
            locks.RemoveAll(existing => existing.HolderId == holderId && existing.OwnerId != holderId);
        }
    }

    /// <summary>Drops the locks at or below an entry that was moved or deleted: they named what is no longer there.</summary>
    public void Forget(Guid ownerId, string path)
    {
        lock (sync)
        {
            locks.RemoveAll(existing => existing.OwnerId == ownerId && (Same(existing.Path, path) || IsBelow(existing.Path, path)));
        }
    }

    internal static bool Covers(FileLock existing, string path) => Same(existing.Path, path) || (existing.Infinite && IsBelow(path, existing.Path));

    private static bool Same(string path, string other) => string.Equals(path, other, NameComparison);

    // The root of a home is the empty path, and holds every other one.
    private static bool IsBelow(string path, string folder) =>
        folder.Length == 0 ? path.Length > 0 : path.StartsWith(folder + "/", NameComparison);

    private void DropExpired()
    {
        var now = clock.GetUtcNow();
        locks.RemoveAll(existing => existing.ExpiresAt <= now);
    }
}
