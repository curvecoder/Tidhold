namespace Tidhold.Sync.Planning;

/// <summary>Stops a round that would delete more than a person usually deletes, so that someone looks at it first.</summary>
/// <param name="MaximumDeletions">Most entries a round may delete on one side.</param>
/// <param name="MaximumDeletedPercent">Largest share of the known entries a round may delete on one side.</param>
/// <param name="MinimumForPercent">Deletions below which the share is not looked at: two files out of three are not a disaster.</param>
internal sealed record DeletionGuard(int MaximumDeletions, int MaximumDeletedPercent, int MinimumForPercent)
{
    /// <summary>Whether the operations delete too much on one side to run without a person's agreement.</summary>
    /// <param name="operations">The plan.</param>
    /// <param name="agreedCount">Entries both sides hold.</param>
    /// <param name="agreedFiles">How many of them are files. Losing all of them is always asked about.</param>
    public bool Stops(IReadOnlyCollection<SyncOperation> operations, int agreedCount, int agreedFiles)
    {
        var local = operations.Where(operation => operation.Action == SyncAction.DeleteLocal).ToList();
        var remote = operations.Where(operation => operation.Action == SyncAction.DeleteRemote).ToList();
        return IsTooMany(local.Count, agreedCount)
            || IsTooMany(remote.Count, agreedCount)
            || IsAll(local.Count(operation => operation.Stamp.Length > 0), agreedFiles)
            || IsAll(remote.Count(operation => operation.Tag.Length > 0), agreedFiles);
    }

    // A person who deletes the only file there is knows it.
    private static bool IsAll(int deletedFiles, int agreedFiles) => agreedFiles > 1 && deletedFiles >= agreedFiles;

    /// <summary>Whether this is more than a person usually does to the files at once.</summary>
    /// <param name="deletions">How many entries are gone or changed.</param>
    /// <param name="agreedCount">Entries both sides hold.</param>
    public bool IsTooMany(int deletions, int agreedCount) =>
        deletions > MaximumDeletions || (deletions >= MinimumForPercent && (long)deletions * 100 > (long)agreedCount * MaximumDeletedPercent);
}
