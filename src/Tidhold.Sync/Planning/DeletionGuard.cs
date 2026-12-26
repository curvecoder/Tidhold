namespace Tidhold.Sync.Planning;

/// <summary>Stops a round that would delete more than a person usually deletes, so that someone looks at it first.</summary>
/// <param name="MaximumDeletions">Most entries a round may delete on one side.</param>
/// <param name="MaximumDeletedPercent">Largest share of the known entries a round may delete on one side.</param>
/// <param name="MinimumForPercent">Deletions below which the share is not looked at: two files out of three are not a disaster.</param>
internal sealed record DeletionGuard(int MaximumDeletions, int MaximumDeletedPercent, int MinimumForPercent)
{
    /// <summary>Whether the operations delete too much on one side to run without a person's agreement.</summary>
    public bool Stops(IReadOnlyCollection<SyncOperation> operations, int agreedCount) =>
        IsTooMany(operations.Count(operation => operation.Action == SyncAction.DeleteLocal), agreedCount)
        || IsTooMany(operations.Count(operation => operation.Action == SyncAction.DeleteRemote), agreedCount);

    private bool IsTooMany(int deletions, int agreedCount) =>
        deletions > MaximumDeletions || (deletions >= MinimumForPercent && (long)deletions * 100 > (long)agreedCount * MaximumDeletedPercent);
}
