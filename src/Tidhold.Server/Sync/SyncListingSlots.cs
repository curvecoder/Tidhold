using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>Counts the full listings each account runs: one walks every folder of the home, so they are not all run at once.</summary>
internal sealed class SyncListingSlots
{
    private readonly UploadSlots _slots = new();

    /// <summary>Takes a slot, or returns null when the account already runs <paramref name="maximum"/> listings.</summary>
    public IDisposable? TryTake(Guid userId, int maximum) => _slots.TryTake(userId, maximum);
}
