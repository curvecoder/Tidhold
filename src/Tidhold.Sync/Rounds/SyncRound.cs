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

    /// <summary>Whether a folder or a file took another name because the server has something else under it.</summary>
    public bool IsSetAside { get; init; }

    /// <summary>What waits for an answer, or null.</summary>
    public PendingDeletions? Pending { get; init; }

    /// <summary>Whether the user may only receive these files.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>The folders whose files the server lets no one change for now.</summary>
    public LockedFolders Locked { get; init; } = LockedFolders.None;

    /// <summary>Time taken to read the folder and to compare both sides, without the transfers.</summary>
    public TimeSpan Comparing { get; init; }

    /// <summary>Whether both sides were compared whole.</summary>
    public bool IsCompared { get; init; }

    /// <summary>Whether something found by the round is left to a comparison of both sides.</summary>
    public bool NeedsComparison { get; init; }

    /// <summary>When a file that was held back may be sent, from now on, or null.</summary>
    public TimeSpan? Later { get; init; }
}

/// <summary>How far a round may go.</summary>
internal enum RoundScope
{
    /// <summary>Only what can be sent or received without comparing both sides whole (ADR 0073).</summary>
    Direct,

    /// <summary>Everything, with a comparison of both sides when one is needed.</summary>
    Complete,
}

/// <summary>Compares the folder with the server once, and brings both to the same state.</summary>
internal sealed partial class SyncRound(
    SyncFolder folder, LocalNames names, ISyncServer server, SyncDatabase database, SyncExecutor executor, SyncMeter meter, SyncSettings settings, TimeProvider clock, ILogger<SyncRound> logger)
{
    /// <summary>Told what is left out from now on, because a folder above one that was has a new name.</summary>
    public Func<LeftOutChoices, CancellationToken, Task>? OnLeftOut { get; set; }

    private readonly LocalListing _listing = new(folder, names, clock, settings.FullScanInterval);

    // Beyond, something is wrong that only a comparison finds.
    private const int MaximumInterrupted = 5;

    private readonly UploadRest _uploads = new(settings, clock);

    // How the last comparison ended, with what was done since. Null when nothing is known: the next round must compare.
    private (SyncResult Result, ServerAccess Access)? _last;

    // Where either side may differ from what both agreed on. Everywhere else was looked at by the last comparison.
    private readonly HashSet<string> _open = new(StringComparer.Ordinal);

    // Whether anything may have changed anywhere, whether something found needs a comparison, and whether the last one left
    // something undone, which is tried again at the next interval.
    private bool _isOpenEverywhere;
    private bool _needsComparison;
    private bool _isSomethingGone;

    // Direct rounds in a row that found something moving under them.
    private int _interrupted;
    private bool _isUnfinished;

    // Made on first use, once the other parts are.
    private DirectPlanner? _planner;
    private SidesReader? _sides;

    private SidesReader Sides => _sides ??= new SidesReader(folder, names, database, () => Mark()) { OnLeftOut = (choices, token) => OnLeftOut?.Invoke(choices, token) ?? Task.CompletedTask };

    private DirectPlanner Direct => _planner ??= new DirectPlanner(folder, names, _listing, database, _uploads, settings, clock);

    /// <summary>Told when the round has something to do, before it does it.</summary>
    public Action? OnWork { get; set; }

    /// <summary>Where the folder changed since the last round, as told by whoever watches it.</summary>
    public ChangedPaths Changes { get; } = new();

    /// <summary>Runs one round that may go as far as it needs.</summary>
    public Task<SyncResult> RunAsync(DeletionAnswer? answer, CancellationToken cancellationToken) => RunAsync(answer, RoundScope.Complete, cancellationToken);

    /// <summary>Runs one round.</summary>
    /// <param name="answer">What the user wants of the deletions announced by the last round, or null.</param>
    /// <param name="scope">How far it may go.</param>
    /// <param name="cancellationToken">Stops between two operations, or in the middle of a transfer.</param>
    public async Task<SyncResult> RunAsync(DeletionAnswer? answer, RoundScope scope, CancellationToken cancellationToken)
    {
        try
        {
            executor.CheckFolder();
        }
        catch
        {
            Forget();
            throw;
        }

        var access = await server.ReadAccessAsync(cancellationToken).ConfigureAwait(false);
        if (access.OnlyFile is { } shared && !folder.Files.Contains(shared, StringComparer.Ordinal))
        {
            // Compared under its old name, it would look deleted.
            throw new ServerUnavailableException(ServerProblem.FolderGone, $"The shared file is now called {shared}. Nothing is deleted on this computer.");
        }

        try
        {
            return await RunAsync(answer, access, scope, cancellationToken).ConfigureAwait(false) with { IsReadOnly = access.IsReadOnly, Locked = access.Locked };
        }
        catch
        {
            // Nothing proves how far it went, nor that the disk was there all along.
            Forget();
            throw;
        }
    }

    private void Forget()
    {
        _listing.Forget();
        _last = null;
    }

    private async Task<SyncResult> RunAsync(DeletionAnswer? answer, ServerAccess access, RoundScope scope, CancellationToken cancellationToken)
    {
        await RefreshRemoteAsync(cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        folder.Today = DateOnly.FromDateTime((server.Date is { } date && date > now ? date : now).UtcDateTime);
        var otherDisks = folder.ReadOtherDisks();
        var started = clock.GetTimestamp();
        var mustReadAll = database.WasCutShort || !database.Knows(folder.ReadMark());
        _isOpenEverywhere |= mustReadAll || !_listing.CanFollow(Changes, otherDisks);
        if (scope == RoundScope.Direct && _last is { } before && (_isOpenEverywhere || before.Access != access))
        {
            return before.Result with { Done = 0, IsCompared = false, NeedsComparison = true };
        }

        var changed = await Task.Run(() => _listing.Refresh(Changes, mustReadAll, otherDisks, cancellationToken), cancellationToken).ConfigureAwait(false);

        // The disk may have gone away while it was read: everything would look deleted.
        executor.CheckFolder();
        _isOpenEverywhere |= changed is null;
        _open.UnionWith(changed?.Keys ?? []);
        if (answer is null && _last is { } last && last.Access == access && await RunDirectAsync(last.Result, access, scope, started, cancellationToken).ConfigureAwait(false) is { } direct)
        {
            return direct;
        }

        OnWork?.Invoke();
        _last = null;
        var compared = await CompareAsync(answer, access, otherDisks, cancellationToken).ConfigureAwait(false);
        var comparing = clock.GetElapsedTime(started);
        if (compared.Ended is { } ended)
        {
            return Settle(ended with { Conflicts = compared.Conflicts, Comparing = comparing }, access);
        }

        var result = await RunMarkedAsync(compared.Plan, compared.Problems, cancellationToken).ConfigureAwait(false) with { Conflicts = compared.Conflicts, Comparing = comparing };
        if (!result.IsSetAside)
        {
            // What a folder set aside holds is seen under its new name by the next round, and was not asked about yet.
            EndFirst();
        }

        return Settle(result, access, isUnfinished: result.Done < compared.Plan.Count);
    }

    // Apart from what follows, for the memory: the lists of both sides end with it. At a first synchronisation they hold every
    // file, and carrying out the plan takes hours.
    private async Task<Comparison> CompareAsync(DeletionAnswer? answer, ServerAccess access, IReadOnlySet<string> otherDisks, CancellationToken cancellationToken)
    {
        await server.GiveUpUploadsAsync(path => _listing.Find(path) is null, cancellationToken).ConfigureAwait(false);
        var sides = await Sides.ReadAsync(_listing.Held, otherDisks, access.IsReadOnly, cancellationToken).ConfigureAwait(false);
        var (snapshot, conflicts) = (sides.Snapshot, sides.Conflicts);
        snapshot = snapshot with { Locked = access.IsReadOnly ? LockedFolders.None : access.Locked, IsServerRight = database.First != FirstComparison.KeepsBoth };
        if (await GiveNamesBackAsync(snapshot, cancellationToken).ConfigureAwait(false) is { } named)
        {
            return new Comparison([], [], conflicts, named);
        }

        var (plan, unsent) = SplitUnsent(SyncPlanner.Plan(snapshot), access);
        _open.Clear();
        if ((await FindOnlyHereAsync(answer, plan, snapshot, cancellationToken).ConfigureAwait(false)
            ?? await FindPendingRestoresAsync(answer, plan, sides, cancellationToken).ConfigureAwait(false)
            ?? await FindPendingAsync(answer, plan, sides, cancellationToken).ConfigureAwait(false)) is { } pending)
        {
            return new Comparison([], [], conflicts, pending);
        }

        var problems = FindProblems(snapshot, unsent);
        if (plan.Count == 0)
        {
            EndFirst();
            return new Comparison([], problems, conflicts, new SyncResult(0, problems, 0, RunAgain: false));
        }

        return new Comparison(plan, problems, conflicts);
    }

    // What can be sent or received without comparing both sides whole, or null when they must be.
    private async Task<SyncResult?> RunDirectAsync(SyncResult last, ServerAccess access, RoundScope scope, long started, CancellationToken cancellationToken)
    {
        var isComplete = scope == RoundScope.Complete;
        if (_isOpenEverywhere || (last.Pending is not null && _open.Count > 0) || (isComplete && _isUnfinished))
        {
            return isComplete ? null : last with { Done = 0, IsCompared = false, NeedsComparison = true };
        }

        // The copy a conflict made of a file is shown to the user, even when it only came from the server.
        var copies = _open.Where(path => ConflictName.OriginalOf(path) is not null).ToList();
        if (copies.Count > 0)
        {
            var conflicts = last.Conflicts.Except(copies, StringComparer.Ordinal).Concat(copies.Where(path => _listing.Find(path)?.Kind == EntryKind.File));
            last = last with { Conflicts = [.. conflicts.Order(StringComparer.Ordinal)] };
            _last = (last, access);
        }

        var mayAct = access with { Locked = LockedFolders.None } == new ServerAccess() && !database.WasReadOnly && folder.Files.Count == 0;
        var held = _open.Where(Direct.IsStillFailed).ToList();
        _open.ExceptWith(held);
        var plan = Direct.Plan(_open, mayAct, access.Locked, _isSomethingGone);
        _isSomethingGone |= plan.NeedsComparison;
        _needsComparison |= plan.NeedsComparison;
        foreach (var path in plan.Gone)
        {
            Changes.Note(path);
        }

        if (isComplete && _needsComparison)
        {
            return null;
        }

        // What came right by itself is no longer told, nor what is tried again.
        _open.ExceptWith(plan.Left);
        var result = last with { Problems = [.. last.Problems.Where(problem => !_open.Contains(problem.Path))] };
        _last = (result, access);
        _open.Clear();
        _open.UnionWith([.. plan.Left, .. held]);
        var comparing = clock.GetElapsedTime(started);
        var later = plan.Later;
        if (plan.Operations.Count > 0)
        {
            var known = result.Problems.Count;
            OnWork?.Invoke();
            result = await RunMarkedAsync(plan.Operations, [.. result.Problems], cancellationToken).ConfigureAwait(false) with { Conflicts = last.Conflicts };

            // A file that changed during its upload is tried again soon, without holding the others back.
            _interrupted = result.RunAgain ? _interrupted + 1 : 0;
            _needsComparison |= _interrupted > MaximumInterrupted;
            later = result.RunAgain && !(later < settings.SettleTime) ? settings.SettleTime : later;
            _isUnfinished |= result.Done < plan.Operations.Count;
            _last = (result with { RunAgain = false }, access);
            Direct.NoteFailures(result.Problems.Skip(known).Select(problem => problem.Path));
        }

        return result with { Done = plan.Operations.Count > 0 ? result.Done : 0, Comparing = comparing, IsCompared = false, NeedsComparison = _needsComparison, Later = later };
    }

    private async Task<SyncResult> RunMarkedAsync(IReadOnlyList<SyncOperation> plan, List<SyncProblem> problems, CancellationToken cancellationToken)
    {
        // Before and after: a backup made in the middle of the round is told from one made at its end.
        var isMarked = Mark();
        meter.Begin(plan);
        SyncResult result;
        try
        {
            result = await RunPlanAsync(plan, problems, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            meter.End();
            MarkEnd(isMarked);
        }

        executor.CheckFolder();
        return result;
    }

    // Also after a round that failed. A disk that goes away loses its last writes, while the database on another disk keeps
    // that they were made: files would look deleted here, or older versions look like the work of the user. Such a disk comes
    // back without this mark, unless it was already gone.
    private void MarkEnd(bool wasMarked)
    {
        try
        {
            executor.CheckFolder();
            if (!Mark() && wasMarked)
            {
                // It took the first mark and refuses this one: it may have refused the last files too, and come back without them.
                database.NoteCut();
            }

            executor.CheckFolder();
        }
        catch (FolderUnavailableException exception)
        {
            LogDiskLost(exception);
            database.NoteCut();
        }
    }

    private List<SyncProblem> FindProblems(SyncSnapshot snapshot, IReadOnlyList<string> unsent) =>
        snapshot.Local.Where(entry => entry.Value.Kind == EntryKind.Unavailable).Select(entry => entry.Key)
            .Concat(snapshot.Remote.Where(entry => entry.Value.Kind == EntryKind.Unavailable).Select(entry => entry.Key))
            .Where(path => !folder.IsKeptOut(path, EntryKind.Unavailable) && !folder.IsSystemLink(path))
            .Select(HighestRefused)
            .Distinct(StringComparer.Ordinal)
            .Select(LeftAlone)
            .Concat(unsent.Select(path => new SyncProblem(path, "It was changed or added here, in a folder shared with you to read only. It stays on this computer.", SyncProblemKind.ReadOnly)))
            .Concat(SyncPlanner.FindHeldFolders(snapshot).Select(path => new SyncProblem(path, "The server has a file of this name, and this folder holds something left out.", SyncProblemKind.HeldFolder)))
            .ToList();

    // Both sides were compared whole, and what the round found was done, but for what failed.
    private SyncResult Settle(SyncResult result, ServerAccess access, bool isUnfinished = false)
    {
        (_isOpenEverywhere, _needsComparison, _isSomethingGone, _isUnfinished, _interrupted) = (false, false, false, isUnfinished || result.RunAgain, 0);
        _last = (result with { RunAgain = false }, access);
        Direct.ForgetFailures();
        Direct.NoteFailures(result.Problems.Select(problem => problem.Path));
        return result with { IsCompared = true };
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

    // A plan ran to its end. What failed is an ordinary file from now on: a lasting failure must not decide of later conflicts.
    private void EndFirst()
    {
        if (database.First != FirstComparison.KeepsBoth)
        {
            database.First = FirstComparison.KeepsBoth;
        }
    }

    // The files only this computer had when the folder was linked, and Tidhold is right (ADR 0079). Null when nothing is asked.
    private async Task<SyncResult?> FindOnlyHereAsync(DeletionAnswer? answer, IReadOnlyList<SyncOperation> plan, SyncSnapshot snapshot, CancellationToken cancellationToken)
    {
        if (database.First != FirstComparison.ServerIsRight || PendingDeletions.OfOnlyHere(plan, snapshot, folder, settings.MaximumPlacesLeftOut) is not { } pending)
        {
            return null;
        }

        if (answer?.Covers(pending) == true)
        {
            switch (answer.Choice)
            {
                case DeletionChoice.DeleteToo:
                    // Alone: what could not go is asked about again, rather than sent by the rest of the plan.
                    List<SyncOperation> trashed = [.. SyncPlanner.Plan(snapshot with { IsOnlyHereDeleted = true }).Where(operation => SyncPlanner.IsDeletion(operation) && !snapshot.Agreed.ContainsKey(operation.Path))];
                    return await RunMarkedAsync(trashed, [], cancellationToken).ConfigureAwait(false) with { RunAgain = true };
                case DeletionChoice.PutBack:
                    database.First = FirstComparison.ServerIsRightAndRestIsSent;
                    return null;
                case DeletionChoice.LeaveOut when await SettleAsync(answer.Choice, pending, cancellationToken).ConfigureAwait(false):
                    return new SyncResult(0, [], 0, RunAgain: true);
            }
        }

        LogOnlyHere(pending.Count);
        return new SyncResult(0, [], pending.Count, RunAgain: false) { Pending = pending };
    }

    // Protected names written in another case, before anything else is decided about them. Null when there are none.
    private async Task<SyncResult?> GiveNamesBackAsync(SyncSnapshot snapshot, CancellationToken cancellationToken)
    {
        var renamed = LockedNames.Find(snapshot, names.Comparer);
        if (renamed.Count == 0)
        {
            return null;
        }

        var result = await RunMarkedAsync(renamed, [], cancellationToken).ConfigureAwait(false);
        return result with { RunAgain = result.Done > 0 };
    }

    // Many protected files changed here at once, as when a program encrypts them. Putting them back would fight it for as long
    // as it runs, and nothing else is done until the user answers.
    private async Task<SyncResult?> FindPendingRestoresAsync(DeletionAnswer? answer, IReadOnlyList<SyncOperation> plan, ComparedSides sides, CancellationToken cancellationToken)
    {
        var restores = plan.Where(SyncPlanner.IsRestoring).ToList();
        if (!GuardOf(settings).IsTooMany(restores.Count, sides.AgreedEntries))
        {
            return null;
        }

        var pending = PendingDeletions.OfProtected(restores, folder, settings.MaximumPlacesLeftOut);
        if (answer?.Covers(pending) == true)
        {
            if (answer.Choice == DeletionChoice.PutBack)
            {
                // Alone, so that a question about deletions does not bring this one back.
                List<SyncOperation> wanted = [.. plan.Where(operation => SyncPlanner.IsRestoring(operation) || operation.Action == SyncAction.CreateLocalFolder)];
                return await RunMarkedAsync(wanted, [], cancellationToken).ConfigureAwait(false) with { RunAgain = true };
            }

            if (answer.Choice == DeletionChoice.LeaveOut && await SettleAsync(answer.Choice, pending, cancellationToken).ConfigureAwait(false))
            {
                return new SyncResult(0, [], 0, RunAgain: true);
            }
        }

        LogTooManyRestores(restores.Count);
        return new SyncResult(0, [], restores.Count, RunAgain: false) { Pending = pending };
    }

    private static DeletionGuard GuardOf(SyncSettings settings) => new(settings.MaximumDeletions, settings.MaximumDeletedPercent, settings.MinimumDeletionsForPercent);

    // How the round ends when many files are gone from one side, or null when it may go on.
    private async Task<SyncResult?> FindPendingAsync(DeletionAnswer? answer, IReadOnlyList<SyncOperation> plan, ComparedSides sides, CancellationToken cancellationToken)
    {
        var deletions = plan.Where(SyncPlanner.IsDeletion).ToList();
        answer = answer is { Kind: not PendingKind.Deletions } ? null : answer;
        if (deletions.Count == 0)
        {
            return null;
        }

        // A file followed by its name is all its link is about: losing it is never usual.
        var mustAsk = deletions.Exists(operation => folder.IsNamed(operation.Path)) || GuardOf(settings).Stops(plan, sides.AgreedEntries, sides.AgreedFiles);
        if (answer is null && !mustAsk)
        {
            return null;
        }

        var pending = PendingDeletions.Of(deletions, sides.Snapshot, folder, settings.MaximumPlacesLeftOut);
        var isAnswered = answer?.Covers(pending) == true;
        if (isAnswered ? answer?.Choice == DeletionChoice.DeleteToo : !mustAsk)
        {
            return null;
        }

        if (isAnswered && await SettleAsync(answer?.Choice, pending, cancellationToken).ConfigureAwait(false))
        {
            _isUnfinished = true;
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
            await keep(new LeftOutChoices(pending.Places, []), cancellationToken).ConfigureAwait(false);
        }

        folder.Excluded = [.. folder.Excluded, .. pending.Places];
        return true;
    }

    /// <summary>Marks the folder and the database, and returns false when the disk refused for another reason than being full.</summary>
    private bool Mark()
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
            return IsFull(exception);
        }

        database.EndMark(mark);
        return true;
    }

    // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL on Windows, ENOSPC on Linux.
    private static bool IsFull(Exception exception) =>
        OperatingSystem.IsWindows() ? exception.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027) : exception.HResult == 28;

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
        var (done, runAgain, isUploadLimit, isSetAside) = (0, false, false, false);
        foreach (var operation in plan)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var succeeded = false;

            // Read again next time whatever the system tells of it, which may come late. The next round proves that both
            // sides agree there.
            foreach (var path in new[] { operation.Path, operation.From }.Where(path => path.Length > 0))
            {
                Changes.Note(path);
                _open.Add(path);
            }

            // The server takes no more uploads for now: the next one would be refused too.
            if (isUploadLimit && operation.Action == SyncAction.Upload)
            {
                continue;
            }

            meter.Start(operation);
            var begun = clock.GetTimestamp();
            try
            {
                succeeded = await executor.RunAsync(operation, cancellationToken).ConfigureAwait(false);
                done += succeeded ? 1 : 0;
                if (succeeded && operation.Action == SyncAction.Upload)
                {
                    _uploads.Note(operation.Path, clock.GetElapsedTime(begun));
                }

                // A conflict leaves a new file to send, and what moved meanwhile must be looked at again.
                isSetAside |= succeeded && operation.Action == SyncAction.SetLocalAside;
                runAgain |= !succeeded || operation.Action is SyncAction.Reconcile or SyncAction.SetLocalAside;
                LogOperation(operation.Action, operation.Path, succeeded);
            }
            catch (Exception exception) when (exception is SyncException or IOException or UnauthorizedAccessException)
            {
                // A file held open, a refused name, a full disk: the other entries go on, and the next round tries again.
                LogFailed(exception, operation.Action, operation.Path);
                problems.Add(new SyncProblem(operation.Path, exception.Message, KindOf(exception)));
                isUploadLimit |= exception is SyncException { IsUploadLimit: true };
            }
            finally
            {
                meter.Finish(operation, succeeded);
            }
        }

        return new SyncResult(done, problems, 0, runAgain) { IsSetAside = isSetAside };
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
            using var listing = database.BeginListing();
            var place = await ListAsync(string.Empty, listing.Add, cancellationToken).ConfigureAwait(false);
            if (!isKnown || untold.Any(path => !IsSame(listing.Find(path), database.ReadEntry(path).Agreed)))
            {
                LogServerForgot();
                Replace(listing, place, listing.FindNotAsAgreed());
                return;
            }

            // All of it is there as it was written: only the word of it is missing, as for a folder that already existed.
            database.ForgetWritten();
        }

        // In the future, the clock of the computer was ahead at the last one. Waiting for that date could take years.
        var age = clock.GetUtcNow() - database.ListedAt;
        if (age >= settings.FullListingInterval || age < TimeSpan.Zero)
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
        using var listing = database.BeginListing();
        var place = await ListAsync(string.Empty, listing.Add, cancellationToken).ConfigureAwait(false);
        Replace(listing, place, []);
    }

    // The full listing finds what was changed on the disk of the server without Tidhold. A file that is gone or older there,
    // with no word of it in the journal, may come from a disk put back as it was some days ago: both versions are kept.
    private async Task CompareListingAsync(CancellationToken cancellationToken)
    {
        var before = database.Cursor ?? string.Empty;
        using var listing = database.BeginListing();
        var place = await ListAsync(string.Empty, listing.Add, cancellationToken).ConfigureAwait(false);
        var (told, isKnown) = await FollowAsync(before, cancellationToken).ConfigureAwait(false);
        if (!isKnown)
        {
            // Another round begins with the cursor the server does not know.
            return;
        }

        // What the journal just changed is among the paths it told of, and is left aside.
        var doubtful = listing.ReadChanges().Where(change => !IsTold(change.Path, told) && (change.Listed is not { } now || ServerTag.IsOlder(now.Tag, change.Known.Tag))).Select(change => change.Path).ToList();
        Replace(listing, place, doubtful);
    }

    private void Replace(RemoteListing listing, string cursor, IReadOnlyCollection<string> doubtful)
    {
        _isOpenEverywhere = true;
        database.ReplaceRemote(listing, cursor, clock.GetUtcNow(), doubtful);
    }

    private static bool IsSame(RemoteEntry? now, AgreedEntry? agreed) => now?.Kind == agreed?.Kind && string.Equals(now?.Tag, agreed?.Tag, StringComparison.Ordinal);

    // A line about a folder covers all it holds, and one about the top covers everything.
    internal static bool IsTold(string path, HashSet<string> told)
    {
        for (var current = path; current.Length > 0; current = SyncFolder.ParentOf(current))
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

        _open.UnionWith(database.ApplyRemote([.. changes.Entries.Select(entry => entry.Path)], found, changes.Cursor));
    }

    // What the changed folders hold. The listing of a folder covers those below it.
    private async Task<IReadOnlyList<ServerEntry>> ReadBelowAsync(ServerChanges changes, CancellationToken cancellationToken)
    {
        var folders = changes.Entries.Where(entry => entry.Kind == EntryKind.Folder).Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal);
        var highest = folders.Where(path => path.Length == 0 || !IsTold(SyncFolder.ParentOf(path), folders)).ToList();
        var below = new List<ServerEntry>();
        if (highest.Count > settings.MaximumFolderListings)
        {
            await ListAsync(string.Empty, TakeTold, cancellationToken).ConfigureAwait(false);
            return below;
        }

        foreach (var path in highest)
        {
            await ListAsync(path, below.Add, cancellationToken).ConfigureAwait(false);
        }

        return below;

        void TakeTold(ServerEntry entry)
        {
            if (IsTold(entry.Path, folders))
            {
                below.Add(entry);
            }
        }
    }

    // Lists a folder to its end, and returns the place in the journal the listing stands for.
    private async Task<string> ListAsync(string path, Action<ServerEntry> take, CancellationToken cancellationToken)
    {
        var listing = await server.ReadTreeAsync(path, take, cancellationToken).ConfigureAwait(false);
        return listing.IsComplete ? listing.Cursor : throw new ServerUnavailableException(ServerProblem.FilesUnavailable, "The server did not list all the files.");
    }

    private static KeyValuePair<string, RemoteEntry> Describe(ServerEntry entry) => new(entry.Path, new RemoteEntry(entry.Kind, entry.Tag));

    [LoggerMessage(Level = LogLevel.Debug, Message = "{Action} {Path}: {Succeeded}")]
    private partial void LogOperation(SyncAction action, string path, bool succeeded);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Action} {Path} failed. The next round tries again.")]
    private partial void LogFailed(Exception exception, SyncAction action, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The mark of the round could not be written in the folder. The synchronisation goes on.")]
    private partial void LogNotMarked(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The folder went away during the round. Nothing is deleted when it is back, and both versions of a file that differs are kept.")]
    private partial void LogDiskLost(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The server no longer knows what this computer last saw, as after a restored backup. Nothing is deleted this time.")]
    private partial void LogServerForgot();

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} deletions wait for an agreement. Nothing was changed.")]
    private partial void LogTooManyDeletions(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} files are only on this computer. They wait for an answer, and nothing was changed.")]
    private partial void LogOnlyHere(int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} files of protected folders were changed or deleted here. They wait for an answer, and nothing was changed.")]
    private partial void LogTooManyRestores(int count);
}
