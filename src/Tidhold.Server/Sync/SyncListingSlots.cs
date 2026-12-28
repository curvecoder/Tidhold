using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>Counts the full listings each account runs: one walks every folder of the home, so they are not all run at once.</summary>
internal sealed class SyncListingSlots
{
    private readonly UploadSlots _slots = new();
    private readonly UploadSlots _comparisons = new();

    /// <summary>
    /// Takes a slot to read the whole of a file for a comparison, or returns null. Counted apart: a device that compares its
    /// files must not keep another one from listing them.
    /// </summary>
    public IDisposable? TryTakeComparison(Guid userId, int maximum) => _comparisons.TryTake(userId, maximum);

    /// <summary>Takes a slot, or returns null when the account already runs <paramref name="maximum"/> listings.</summary>
    public IDisposable? TryTake(Guid userId, int maximum) => _slots.TryTake(userId, maximum);
}
