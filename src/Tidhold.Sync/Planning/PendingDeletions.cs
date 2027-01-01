using Tidhold.Sync.Local;

namespace Tidhold.Sync.Planning;

/// <summary>What the user wants of deletions that waited (ADR 0063).</summary>
internal enum DeletionChoice
{
    /// <summary>Delete on the other side too.</summary>
    DeleteToo,

    /// <summary>Keep the files where they are, without synchronising them any more.</summary>
    LeaveOut,

    /// <summary>Send or download them again.</summary>
    PutBack,
}

/// <summary>What a question to the user is about. An answer to one is never taken for another.</summary>
internal enum PendingKind
{
    /// <summary>Many files gone from one side.</summary>
    Deletions,

    /// <summary>Files of protected folders, changed or gone here, that the server's version would take the place of (ADR 0076).</summary>
    Protected,

    /// <summary>Files only the computer had when its folder was linked (ADR 0079). To delete them puts them in its trash.</summary>
    OnlyHere,
}

/// <summary>An answer of the user. It is good for the deletions that were announced, and others are asked about again.</summary>
/// <param name="Choice">What the user wants.</param>
/// <param name="Count">How many deletions were announced.</param>
/// <param name="Shown">What the user saw, or null when only the number is known, as on the command line.</param>
internal sealed record DeletionAnswer(DeletionChoice Choice, int Count, PendingDeletions? Shown = null)
{
    /// <summary>The question it answers.</summary>
    public PendingKind Kind { get; init; } = Shown?.Kind ?? PendingKind.Deletions;

    /// <summary>Whether the answer was given for these deletions.</summary>
    public bool Covers(PendingDeletions pending)
    {
        if (pending.Kind != Kind)
        {
            return false;
        }

        if (pending.Count > Count || Shown is not { } shown)
        {
            return pending.Count <= Count;
        }

        // A folder that came back in part still stands for what it lacks.
        var places = shown.Places.ToHashSet(StringComparer.Ordinal);
        return pending.LostInTidhold <= shown.LostInTidhold
            && pending.Count - pending.LostInTidhold <= shown.Count - shown.LostInTidhold
            && pending.Places.All(path => IsAtOrBelow(path, places));
    }

    private static bool IsAtOrBelow(string path, HashSet<string> places)
    {
        for (var end = path.Length; end > 0; end = path.LastIndexOf('/', end - 1))
        {
            if (places.Contains(path[..end]))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>What one side lost.</summary>
/// <param name="IsTidhold">Whether it is Tidhold, and not the computer.</param>
/// <param name="Count">How many entries.</param>
/// <param name="Places">How many places stand for them.</param>
/// <param name="First">The first of these places, to name them.</param>
internal sealed record LostSide(bool IsTidhold, int Count, int Places, IReadOnlyList<string> First);

/// <summary>Deletions that wait for the user.</summary>
/// <param name="Count">How many entries.</param>
/// <param name="LostInTidhold">How many of them are gone from Tidhold. The others are gone from the computer.</param>
/// <param name="Places">The highest files and folders one side lost, which stand for all the entries.</param>
/// <param name="CanLeaveOut">Whether they may be kept without being synchronised.</param>
internal sealed record PendingDeletions(int Count, int LostInTidhold, IReadOnlyList<string> Places, bool CanLeaveOut)
{
    /// <summary>Those of the places that are gone from Tidhold. The others are gone from the computer.</summary>
    public IReadOnlyList<string> PlacesInTidhold { get; init; } = [];

    /// <summary>What the question is about.</summary>
    public PendingKind Kind { get; init; }

    public bool IsProtected => Kind == PendingKind.Protected;

    /// <summary>Size of the files, when they are only on the computer.</summary>
    public long Bytes { get; init; }

    // Enough to recognise what is meant. A longer list would not be read.
    private const int Named = 5;

    /// <summary>Tells the places to name to the user.</summary>
    public IReadOnlyList<string> TakeFirstPlaces() => [.. Places.Take(Named)];

    /// <summary>
    /// Tells each side that lost something, or nothing when the question is not about that. Both may have, and the user must
    /// know which files are where before choosing.
    /// </summary>
    public IReadOnlyList<LostSide> ReadSides()
    {
        if (Kind != PendingKind.Deletions)
        {
            return [];
        }

        // One side only: all the places are of it.
        var inTidhold = LostInTidhold == Count ? Places : PlacesInTidhold;
        LostSide[] sides =
        [
            new LostSide(IsTidhold: true, LostInTidhold, inTidhold.Count, [.. inTidhold.Take(Named)]),
            SideOfComputer(LostInTidhold == 0 ? Places : [.. Places.Except(PlacesInTidhold, StringComparer.Ordinal)]),
        ];
        return [.. sides.Where(side => side.Count > 0)];
    }

    private LostSide SideOfComputer(IReadOnlyList<string> places) => new(IsTidhold: false, Count - LostInTidhold, places.Count, [.. places.Take(Named)]);

    /// <summary>Tells the deletions of a plan.</summary>
    /// <param name="deletions">The deletions.</param>
    /// <param name="snapshot">What the plan was made from.</param>
    /// <param name="folder">The synchronised folder.</param>
    /// <param name="maximumPlaces">Most places that may be left out at once.</param>
    public static PendingDeletions Of(IReadOnlyCollection<SyncOperation> deletions, SyncSnapshot snapshot, SyncFolder folder, int maximumPlaces)
    {
        var inTidhold = deletions.Where(operation => operation.Action == SyncAction.DeleteLocal).Select(operation => operation.Path).ToList();
        var onComputer = deletions.Where(operation => operation.Action != SyncAction.DeleteLocal).Select(operation => operation.Path).ToList();
        var placesInTidhold = FindPlaces(inTidhold, snapshot.Remote.ContainsKey, snapshot.Remote.Keys, snapshot, maximumPlaces);
        var places = placesInTidhold
            .Concat(FindPlaces(onComputer, snapshot.Local.ContainsKey, snapshot.Local.Keys, snapshot, maximumPlaces))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return new PendingDeletions(deletions.Count, inTidhold.Count, places, places.Count <= maximumPlaces && !places.Exists(folder.IsNamed))
        {
            PlacesInTidhold = [.. placesInTidhold.Order(StringComparer.OrdinalIgnoreCase)],
        };
    }

    /// <summary>
    /// Tells the changes of protected files a plan would undo. Most of these files are still there, some under another name
    /// that must be left out with the first one. When there are too many, the folder that holds them stands for them.
    /// </summary>
    /// <param name="restores">What the plan would undo.</param>
    /// <param name="folder">The synchronised folder.</param>
    /// <param name="maximumPlaces">Most places that may be left out at once.</param>
    public static PendingDeletions OfProtected(IReadOnlyCollection<SyncOperation> restores, SyncFolder folder, int maximumPlaces)
    {
        var places = Highest(restores.SelectMany(operation => new[] { operation.Path, operation.From }).Where(path => path.Length > 0));
        if (places.Count > maximumPlaces)
        {
            places = Highest(places.Select(path => ParentOf(path) is { Length: > 0 } parent ? parent : path));
        }

        return new PendingDeletions(restores.Count, 0, places, places.Count <= maximumPlaces && !places.Exists(folder.IsNamed)) { Kind = PendingKind.Protected };
    }

    /// <summary>Tells the files only the computer had when its folder was linked, or null when there are none (ADR 0079).</summary>
    /// <param name="plan">The plan, which would send them.</param>
    /// <param name="snapshot">What the plan was made from.</param>
    /// <param name="folder">The synchronised folder.</param>
    /// <param name="maximumPlaces">Most places that may be left out at once.</param>
    public static PendingDeletions? OfOnlyHere(IReadOnlyCollection<SyncOperation> plan, SyncSnapshot snapshot, SyncFolder folder, int maximumPlaces)
    {
        var added = plan.Where(operation => operation.Action is SyncAction.Upload or SyncAction.CreateRemoteFolder && !snapshot.Agreed.ContainsKey(operation.Path)).ToList();
        var files = added.Where(operation => operation.Action == SyncAction.Upload).ToList();
        if (files.Count == 0)
        {
            return null;
        }

        var places = Highest(added.Select(operation => operation.Path));
        return new PendingDeletions(files.Count, 0, places, places.Count <= maximumPlaces && !places.Exists(folder.IsNamed))
        {
            Kind = PendingKind.OnlyHere,
            Bytes = files.Sum(operation => SyncFolder.LengthOf(operation.Stamp)),
        };
    }

    // Without those another one holds.
    private static List<string> Highest(IEnumerable<string> paths)
    {
        var all = paths.ToHashSet(StringComparer.Ordinal);
        return [.. all.Where(path => !IsBelow(path, all)).Order(StringComparer.OrdinalIgnoreCase)];
    }

    private static bool IsBelow(string path, HashSet<string> tops)
    {
        for (var above = ParentOf(path); above.Length > 0; above = ParentOf(above))
        {
            if (tops.Contains(above))
            {
                return true;
            }
        }

        return false;
    }

    private static HashSet<string> FindPlaces(List<string> lost, Func<string, bool> isHeld, IEnumerable<string> held, SyncSnapshot snapshot, int maximum)
    {
        var places = lost.Select(path => HighestLost(path, isHeld, snapshot.Agreed)).ToHashSet(StringComparer.Ordinal);
        if (places.Count <= maximum)
        {
            return places;
        }

        // A folder emptied of its many files stands for them, as long as it holds nothing else on that side.
        var notEmpty = held.Select(ParentOf).ToHashSet(StringComparer.Ordinal);
        return places.Select(path => ParentOf(path) is { Length: > 0 } parent && !notEmpty.Contains(parent) && !snapshot.PartlySame.Contains(parent) ? parent : path).ToHashSet(StringComparer.Ordinal);
    }

    private static string HighestLost(string path, Func<string, bool> isHeld, IReadOnlyDictionary<string, AgreedEntry> agreed)
    {
        for (var above = ParentOf(path); above.Length > 0 && !isHeld(above) && agreed.ContainsKey(above); above = ParentOf(above))
        {
            path = above;
        }

        return path;
    }

    private static string ParentOf(string path) => path.LastIndexOf('/') is >= 0 and var end ? path[..end] : string.Empty;
}
