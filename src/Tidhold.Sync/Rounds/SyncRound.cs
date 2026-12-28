using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Remote;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Rounds;

/// <summary>One entry that was left alone, and why.</summary>
internal sealed record SyncProblem(string Path, string Reason, SyncProblemKind Kind);

/// <summary>How a round went.</summary>
/// <param name="Done">Operations that changed something on either side.</param>
/// <param name="Problems">Entries left alone, to show to the user.</param>
/// <param name="NeedsAgreement">Deletions that wait for the user's answer, or 0. Nothing was done in that case.</param>
/// <param name="RunAgain">Whether something moved during the round, which another round must look at.</param>
internal sealed record SyncResult(int Done, IReadOnlyList<SyncProblem> Problems, int NeedsAgreement, bool RunAgain)
{
    /// <summary>Files kept twice because both sides changed them. The user chooses.</summary>
    public IReadOnlyList<string> Conflicts { get; init; } = [];

    /// <summary>What waits for an answer, or null.</summary>
    public PendingDeletions? Pending { get; init; }

    /// <summary>Whether the user may only receive these files.</summary>
    public bool IsReadOnly { get; init; }
}

/// <summary>Compares the folder with the server once, and brings both to the same state.</summary>
internal sealed partial class SyncRound(
    SyncFolder folder, LocalNames names, ISyncServer server, SyncDatabase database, SyncExecutor executor, SyncMeter meter, SyncSettings settings, TimeProvider clock, ILogger<SyncRound> logger)
{
    /// <summary>Told the paths that are left out from now on, because a folder above one that was has a new name.</summary>
    public Func<IReadOnlyList<string>, CancellationToken, Task>? OnLeftOut { get; set; }

    /// <summary>Runs one round.</summary>
    /// <param name="answer">What the user wants of the deletions announced by the last round, or null.</param>
    /// <param name="cancellationToken">Stops between two operations, or in the middle of a transfer.</param>
    public async Task<SyncResult> RunAsync(DeletionAnswer? answer, CancellationToken cancellationToken)
    {
        executor.CheckFolder();
        var access = await server.ReadAccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.OnlyFile is { } shared && !folder.Files.Contains(shared, StringComparer.Ordinal))
        {
            // Compared under its old name, it would look deleted.
            throw new ServerUnavailableException(ServerProblem.FolderGone, $"The shared file is now called {shared}. Nothing is deleted on this computer.");
        }

        return await RunAsync(answer, access, cancellationToken).ConfigureAwait(false) with { IsReadOnly = access.IsReadOnly };
    }

    private async Task<SyncResult> RunAsync(DeletionAnswer? answer, ServerAccess access, CancellationToken cancellationToken)
    {
        await RefreshRemoteAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        folder.Today = DateOnly.FromDateTime((server.Date is { } date && date > now ? date : now).UtcDateTime);
        var otherDisks = folder.ReadOtherDisks();
        var local = await Task.Run(() => LocalScanner.Scan(folder, names, otherDisks, cancellationToken), cancellationToken).ConfigureAwait(false);

        // The disk may have gone away while it was read: everything would look deleted.
        executor.CheckFolder();
        if (access.IsReadOnly)
        {
            local = NameClashes.TakeNamesOf(database.ReadRemote().Keys, local, names);
        }

        var agreed = ReadAgreed(local, otherDisks, access.IsReadOnly);
        await server.GiveUpUploadsAsync(path => !local.ContainsKey(path), cancellationToken).ConfigureAwait(false);
        var remote = NameClashes.Mark(local, database.ReadRemote().Where(entry => folder.IsFollowed(entry.Key)).ToDictionary(StringComparer.Ordinal), agreed, names);
        await FollowRenamesAsync(local, remote, agreed, cancellationToken).ConfigureAwait(false);
        LeaveExcluded(local, remote);
        var conflicts = local.Where(entry => entry.Value.Kind == EntryKind.File && ConflictName.OriginalOf(entry.Key) is not null).Select(entry => entry.Key).Order(StringComparer.Ordinal).ToList();

        // What is missing here comes back when it may not be deleted there.
        var snapshot = new SyncSnapshot(local, remote, agreed, MayDeleteRemote: !access.IsReadOnly);
        var (plan, unsent) = SplitUnsent(SyncPlanner.Plan(snapshot), access);
        if (await FindPendingAsync(answer, plan, snapshot, cancellationToken).ConfigureAwait(false) is { } pending)
        {
            return pending with { Conflicts = conflicts };
        }

        var problems = local.Where(entry => entry.Value.Kind == EntryKind.Unavailable).Select(entry => entry.Key)
            .Concat(remote.Where(entry => entry.Value.Kind == EntryKind.Unavailable).Select(entry => entry.Key))
            .Where(path => !folder.IsExcluded(path) && !folder.IsSystemLink(path))
            .Select(HighestRefused)
            .Distinct(StringComparer.Ordinal)
            .Select(LeftAlone)
            .Concat(unsent.Select(path => new SyncProblem(path, "It was changed or added here, in a folder shared with you to read only. It stays on this computer.", SyncProblemKind.ReadOnly)))
            .ToList();
        if (plan.Count == 0)
        {
            return new SyncResult(0, problems, 0, RunAgain: false) { Conflicts = conflicts };
        }

        // Before and after: a backup made in the middle of the round is told from one made at its end.
        Mark();
        meter.Begin(plan);
        SyncResult result;
        try
        {
            result = await RunPlanAsync(plan, problems, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            meter.End();
        }

        Mark();
        return result with { Conflicts = conflicts };
    }

    // In a read-only share nothing is sent. The files that differ stay as the user left them, and are told.
    private static (IReadOnlyList<SyncOperation> Plan, IReadOnlyList<string> Unsent) SplitUnsent(IReadOnlyList<SyncOperation> plan, ServerAccess access)
    {
        if (!access.IsReadOnly)
        {
            // The place of a file shared alone holds nothing else: the second version of a conflict waits here for the user.
            return (access.OnlyFile is { } only ? [.. plan.Where(operation => operation.Action != SyncAction.Upload || string.Equals(operation.Path, only, StringComparison.Ordinal))] : plan, []);
        }

        var received = plan.Where(operation => operation.Action is not (SyncAction.Upload or SyncAction.CreateRemoteFolder or SyncAction.MoveRemote or SyncAction.DeleteRemote)).ToList();
        return (received, [.. plan.Where(operation => operation.Action == SyncAction.Upload).Select(operation => operation.Path)]);
    }

    // How the round ends when many files are gone from one side, or null when it may go on.
    private async Task<SyncResult?> FindPendingAsync(DeletionAnswer? answer, IReadOnlyList<SyncOperation> plan, SyncSnapshot snapshot, CancellationToken cancellationToken)
    {
        var deletions = plan.Where(SyncPlanner.IsDeletion).ToList();
        if (deletions.Count == 0)
        {
            return null;
        }

        // A file followed by its name is all its link is about: losing it is never usual.
        var guard = new DeletionGuard(settings.MaximumDeletions, settings.MaximumDeletedPercent, settings.MinimumDeletionsForPercent);
        var mustAsk = deletions.Exists(operation => folder.IsNamed(operation.Path)) || guard.Stops(plan, snapshot.Agreed.Count, snapshot.Agreed.Values.Count(entry => entry.Kind == EntryKind.File));
        if (answer is null && !mustAsk)
        {
            return null;
        }

        var pending = PendingDeletions.Of(deletions, snapshot, folder, settings.MaximumPlacesLeftOut);
        var isAnswered = answer?.Covers(pending) == true;
        if (isAnswered ? answer?.Choice == DeletionChoice.DeleteToo : !mustAsk)
        {
            return null;
        }

        if (isAnswered && await SettleAsync(answer?.Choice, pending, cancellationToken).ConfigureAwait(false))
        {
            return new SyncResult(0, [], 0, RunAgain: true);
        }

        LogTooManyDeletions(deletions.Count);
        return new SyncResult(0, [], deletions.Count, RunAgain: false) { Pending = pending };
    }

    // The user keeps what the other side lost (ADR 0063). Nothing is copied here: the next round compares both sides again.
    private async Task<bool> SettleAsync(DeletionChoice? choice, PendingDeletions pending, CancellationToken cancellationToken)
    {
        if (choice == DeletionChoice.PutBack)
        {
            database.ForgetAgreedBelow(pending.Places);
            return true;
        }

        if (!pending.CanLeaveOut)
        {
            return false;
        }

        // Kept before anything is done: a stop in the middle must not forget it.
        if (OnLeftOut is { } keep)
        {
            await keep(pending.Places, cancellationToken).ConfigureAwait(false);
        }

        folder.Excluded = [.. folder.Excluded, .. pending.Places];
        return true;
    }

    // The same as what cannot be read: nothing is done at or below it, and the folders above it stay.
    private void LeaveExcluded(Dictionary<string, LocalEntry> local, Dictionary<string, RemoteEntry> remote)
    {
        var leftOut = local.Keys.Concat(remote.Keys).Where(folder.IsExcluded).ToHashSet(StringComparer.Ordinal);
        foreach (var path in leftOut)
        {
            local.Remove(path);
            remote.Remove(path);
        }

        // By the name each side gives them, which may differ from the user's choice by its case.
        foreach (var path in leftOut.Where(path => !folder.IsExcluded(ParentOf(path))))
        {
            local[path] = new LocalEntry(EntryKind.Unavailable);
        }
    }

    // A choice is a path. Once a folder above it has another name, what it leaves out would be sent or downloaded as new.
    private async Task FollowRenamesAsync(Dictionary<string, LocalEntry> local, Dictionary<string, RemoteEntry> remote, Dictionary<string, AgreedEntry> agreed, CancellationToken cancellationToken)
    {
        var renamed = folder.Excluded
            .SelectMany(path => FindRenamed(path, local.Keys, agreed).Concat(FindRenamed(path, remote.Keys, agreed)))
            .Where(path => !folder.IsExcluded(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (renamed.Count == 0)
        {
            return;
        }

        // Kept before anything is done: a stop in the middle must not forget it.
        if (OnLeftOut is { } keep)
        {
            await keep(renamed, cancellationToken).ConfigureAwait(false);
        }

        folder.Excluded = [.. folder.Excluded, .. renamed];
    }

    private static IEnumerable<string> FindRenamed(string leftOut, IReadOnlyCollection<string> side, Dictionary<string, AgreedEntry> agreed)
    {
        // The highest folder above it that both sides had, and that this one no longer has.
        var gone = string.Empty;
        for (var above = ParentOf(leftOut); above.Length > 0; above = ParentOf(above))
        {
            gone = side.Contains(above, StringComparer.OrdinalIgnoreCase) ? gone : above;
        }

        if (gone.Length == 0 || !agreed.Keys.Contains(gone, StringComparer.OrdinalIgnoreCase))
        {
            return [];
        }

        var below = leftOut[gone.Length..];
        return side.Where(path => path.Length > below.Length && path.EndsWith(below, StringComparison.OrdinalIgnoreCase) && !agreed.ContainsKey(path[..^below.Length]));
    }

    // What both sides agreed on, without what an accident on this computer makes doubtful.
    private Dictionary<string, AgreedEntry> ReadAgreed(Dictionary<string, LocalEntry> local, IReadOnlySet<string> otherDisks, bool isReadOnly)
    {
        if (database.WasCutShort || !database.Knows(folder.ReadMark()))
        {
            database.KeepAgreedOnlyWhereHeld(local);
            Mark();
        }

        // What was deleted here while the files could only be received was to come back. It is not to be deleted there once the
        // right to write is given.
        if (database.WasReadOnly && !isReadOnly)
        {
            var held = local.Keys.ToHashSet(names.Comparer);
            database.ForgetAgreed(path => !held.Contains(path));
        }

        database.NoteReadOnly(isReadOnly);

        // Taken back later, an excluded folder is compared as a new one.
        // So is a file followed again after it was not.
        database.ForgetAgreed(path => folder.IsExcluded(path) || !folder.IsFollowed(path));

        // Once its disk goes away, the place it is mounted on is an empty folder: its files must not look deleted.
        foreach (var disk in otherDisks)
        {
            database.ForgetAgreedBelow(Path.GetRelativePath(folder.Root, disk).Replace(Path.DirectorySeparatorChar, '/'));
        }

        return database.ReadAgreed();
    }

    private void Mark()
    {
        var mark = Guid.NewGuid().ToString("N");
        database.BeginMark(folder.ReadMark(), mark);
        try
        {
            folder.WriteMark(mark);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A full disk above all: the deletions that would free it must go on. The folder keeps its mark, still known.
            LogNotMarked(exception);
            return;
        }

        database.EndMark(mark);
    }

    // The folder whose name is refused, rather than each file below it, whose own name may be good.
    private string HighestRefused(string path)
    {
        for (var end = path.IndexOf('/', StringComparison.Ordinal); end > 0; end = path.IndexOf('/', end + 1))
        {
            if (!names.CanHold(path[..end]))
            {
                return path[..end];
            }
        }

        return path;
    }

    private SyncProblem LeftAlone(string path) => path switch
    {
        _ when !names.CanHold(path) => new SyncProblem(path, "Its name is not allowed on one of the two sides: characters that may be invisible, a word Windows keeps for itself, or a length.", SyncProblemKind.Name),
        _ when folder.LeadsElsewhere(path) => new SyncProblem(path, "It is a link to another place. Links are not followed.", SyncProblemKind.Link),
        _ => new SyncProblem(path, "It cannot be read, or its name is set aside or too close to another one.", SyncProblemKind.CannotBeHeld),
    };

    private static SyncProblemKind KindOf(Exception exception) => exception switch
    {
        SyncException { IsTooLarge: true } => SyncProblemKind.TooLarge,
        SyncException => SyncProblemKind.Refused,
        UnauthorizedAccessException => SyncProblemKind.NoAccess,
        _ => SyncProblemKind.DiskRefuses,
    };

    private async Task<SyncResult> RunPlanAsync(IReadOnlyList<SyncOperation> plan, List<SyncProblem> problems, CancellationToken cancellationToken)
    {
        var (done, runAgain) = (0, false);
        foreach (var operation in plan)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var succeeded = false;
            meter.Start(operation);
            try
            {
                succeeded = await executor.RunAsync(operation, cancellationToken).ConfigureAwait(false);
                done += succeeded ? 1 : 0;

                // A conflict leaves a new file to send, and what moved meanwhile must be looked at again.
                runAgain |= !succeeded || operation.Action is SyncAction.Reconcile or SyncAction.SetLocalAside;
                LogOperation(operation.Action, operation.Path, succeeded);
            }
            catch (Exception exception) when (exception is SyncException or IOException or UnauthorizedAccessException)
            {
                // A file held open, a refused name, a full disk: the other entries go on, and the next round tries again.
                LogFailed(exception, operation.Action, operation.Path);
                problems.Add(new SyncProblem(operation.Path, exception.Message, KindOf(exception)));
            }
            finally
            {
                meter.Finish(operation, succeeded);
            }
        }

        return new SyncResult(done, problems, 0, runAgain);
    }

    // Brings what is known of the server up to date: by its journal, or by a full listing at regular intervals and whenever
    // the journal cannot tell.
    private async Task RefreshRemoteAsync(CancellationToken cancellationToken)
    {
        if (database.Cursor is not { Length: > 0 } cursor)
        {
            await ReadAllAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        // What this computer wrote must be in the journal, each path by its own name: a folder made in the same round may be
        // in the backup without the file it received next. If not, a backup was restored that is older than those writes,
        // even when the server still knows the cursor.
        var (_, isKnown) = await FollowAsync(cursor, cancellationToken).ConfigureAwait(false);
        var untold = database.ReadWritten();
        if (!isKnown || untold.Count > 0)
        {
            var tree = await ReadWholeAsync(string.Empty, cancellationToken).ConfigureAwait(false);
            var held = EntriesOf(tree);
            var agreed = database.ReadAgreed();
            if (!isKnown || untold.Any(path => !IsSame(held.GetValueOrDefault(path), agreed.GetValueOrDefault(path))))
            {
                LogServerForgot();
                Replace(tree, held, agreed.Where(entry => !IsSame(held.GetValueOrDefault(entry.Key), entry.Value)).Select(entry => entry.Key));
                return;
            }

            // All of it is there as it was written: only the word of it is missing, as for a folder that already existed.
            database.ForgetWritten();
        }

        if (clock.GetUtcNow() - database.ListedAt >= settings.FullListingInterval)
        {
            await CompareListingAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    // Reads the journal to its end and applies it. Returns the paths it told of, or false when the server lost the place.
    private async Task<(HashSet<string> Told, bool IsKnown)> FollowAsync(string cursor, CancellationToken cancellationToken)
    {
        var told = new HashSet<string>(StringComparer.Ordinal);
        ServerChanges changes;
        do
        {
            changes = await server.ReadChangesAsync(cursor, cancellationToken).ConfigureAwait(false);
            if (changes.Reset)
            {
                return (told, false);
            }

            await ApplyAsync(changes, cancellationToken).ConfigureAwait(false);
            told.UnionWith(changes.Entries.Select(entry => entry.Path));
            cursor = changes.Cursor;
        }
        while (changes.More);

        return (told, true);
    }

    private async Task ReadAllAsync(CancellationToken cancellationToken)
    {
        var tree = await ReadWholeAsync(string.Empty, cancellationToken).ConfigureAwait(false);
        Replace(tree, EntriesOf(tree), []);
    }

    // The full listing finds what was changed on the disk of the server without Tidhold. A file that is gone or older there,
    // with no word of it in the journal, may come from a disk put back as it was some days ago: both versions are kept.
    private async Task CompareListingAsync(CancellationToken cancellationToken)
    {
        var before = database.Cursor ?? string.Empty;
        var tree = await ReadWholeAsync(string.Empty, cancellationToken).ConfigureAwait(false);
        var held = EntriesOf(tree);
        var known = database.ReadRemote();
        var (told, isKnown) = await FollowAsync(before, cancellationToken).ConfigureAwait(false);
        if (!isKnown)
        {
            // Another round begins with the cursor the server does not know.
            return;
        }

        var doubtful = known
            .Where(entry => !IsTold(entry.Key, told))
            .Where(entry => !held.TryGetValue(entry.Key, out var now) || ServerTag.IsOlder(now.Tag, entry.Value.Tag))
            .Select(entry => entry.Key);
        Replace(tree, held, doubtful);
    }

    private void Replace(ServerTree tree, Dictionary<string, RemoteEntry> held, IEnumerable<string> doubtful) =>
        database.ReplaceRemote(held, tree.Cursor, clock.GetUtcNow(), [.. doubtful]);

    private static Dictionary<string, RemoteEntry> EntriesOf(ServerTree tree)
    {
        var held = new Dictionary<string, RemoteEntry>(StringComparer.Ordinal);
        foreach (var (path, entry) in tree.Entries.Select(Describe).Where(entry => entry.Value.Kind != EntryKind.Missing))
        {
            held[path] = entry;
        }

        return held;
    }

    private static bool IsSame(RemoteEntry? now, AgreedEntry? agreed) => now?.Kind == agreed?.Kind && string.Equals(now?.Tag, agreed?.Tag, StringComparison.Ordinal);

    // A line about a folder covers all it holds, and one about the top covers everything.
    private static bool IsTold(string path, HashSet<string> told)
    {
        for (var current = path; current.Length > 0; current = ParentOf(current))
        {
            if (told.Contains(current))
            {
                return true;
            }
        }

        return told.Contains(string.Empty);
    }

    // Of a folder, the journal only says that anything below it may have changed: it is listed again.
    private async Task ApplyAsync(ServerChanges changes, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, RemoteEntry>(StringComparer.Ordinal);
        foreach (var entry in changes.Entries)
        {
            if (entry.Path.Length == 0 && entry.Kind != EntryKind.Folder)
            {
                throw new ServerUnavailableException(ServerProblem.FilesUnavailable, "The server says that all the files are gone.");
            }

            if (entry.Path.Length > 0)
            {
                found[entry.Path] = Describe(entry).Value;
            }

        }

        foreach (var below in await ReadBelowAsync(changes, cancellationToken).ConfigureAwait(false))
        {
            found[below.Path] = Describe(below).Value;
        }

        database.ApplyRemote(changes.Entries.Select(entry => entry.Path), found, changes.Cursor);
    }

    // What the changed folders hold. The listing of a folder covers those below it.
    private async Task<IReadOnlyList<ServerEntry>> ReadBelowAsync(ServerChanges changes, CancellationToken cancellationToken)
    {
        var folders = changes.Entries.Where(entry => entry.Kind == EntryKind.Folder).Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal);
        var highest = folders.Where(path => path.Length == 0 || !IsTold(ParentOf(path), folders)).ToList();
        if (highest.Count > settings.MaximumFolderListings)
        {
            return [.. (await ReadWholeAsync(string.Empty, cancellationToken).ConfigureAwait(false)).Entries.Where(entry => IsTold(entry.Path, folders))];
        }

        var below = new List<ServerEntry>();
        foreach (var path in highest)
        {
            below.AddRange((await ReadWholeAsync(path, cancellationToken).ConfigureAwait(false)).Entries);
        }

        return below;
    }

    private static string ParentOf(string path) => path.LastIndexOf('/') is > 0 and var end ? path[..end] : string.Empty;

    private async Task<ServerTree> ReadWholeAsync(string path, CancellationToken cancellationToken)
    {
        var tree = await server.ReadTreeAsync(path, cancellationToken).ConfigureAwait(false);
        return tree.IsComplete ? tree : throw new ServerUnavailableException(ServerProblem.FilesUnavailable, "The server did not list all the files.");
    }

    private static KeyValuePair<string, RemoteEntry> Describe(ServerEntry entry) => new(entry.Path, new RemoteEntry(entry.Kind, entry.Tag));

    [LoggerMessage(Level = LogLevel.Debug, Message = "{Action} {Path}: {Succeeded}")]
    private partial void LogOperation(SyncAction action, string path, bool succeeded);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Action} {Path} failed. The next round tries again.")]
    private partial void LogFailed(Exception exception, SyncAction action, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The mark of the round could not be written in the folder. The synchronisation goes on.")]
    private partial void LogNotMarked(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The server no longer knows what this computer last saw, as after a restored backup. Nothing is deleted this time.")]
    private partial void LogServerForgot();

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} deletions wait for an agreement. Nothing was changed.")]
    private partial void LogTooManyDeletions(int count);
}
