using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Rounds;

/// <summary>How far a round is. What is only compared is counted apart: it moves no content (ADR 0079).</summary>
/// <param name="FilesDone">Files sent, received or given up.</param>
/// <param name="FilesTotal">Files the round has to send or receive.</param>
/// <param name="BytesDone">Bytes of these files, with those of the file under way.</param>
/// <param name="BytesTotal">Bytes of all these files.</param>
/// <param name="Path">File under way, or empty between two files.</param>
/// <param name="IsUpload">Whether that file goes to the server.</param>
/// <param name="FileDone">Bytes of that file already sent or received.</param>
/// <param name="FileSize">Length of that file.</param>
/// <param name="BytesPerSecond">Speed over the last moments.</param>
/// <param name="Remaining">Time left, or null while the speed changes too much to tell.</param>
internal sealed record SyncProgress(
    int FilesDone, int FilesTotal, long BytesDone, long BytesTotal, string Path, bool IsUpload, long FileDone, long FileSize, long BytesPerSecond, TimeSpan? Remaining)
{
    /// <summary>Files both sides hold that were compared. Those that differ then count with the files to send or receive.</summary>
    public int ComparedDone { get; init; }

    /// <summary>Files both sides hold that the round has to compare.</summary>
    public int ComparedTotal { get; init; }

    /// <summary>Entries deleted or given up. The deletions come after all the rest.</summary>
    public int DeletedDone { get; init; }

    /// <summary>Entries the round has to delete.</summary>
    public int DeletedTotal { get; init; }

    /// <summary>Whether only deletions are left.</summary>
    public bool IsDeleting => DeletedTotal > 0 && FilesDone >= FilesTotal && ComparedDone >= ComparedTotal;
}

/// <summary>How far the deletions of a round are.</summary>
/// <param name="Done">Entries deleted or given up.</param>
/// <param name="Total">Entries the round has to delete.</param>
internal sealed record DeletionProgress(int Done, int Total);

/// <summary>A change made on one side to follow the other.</summary>
/// <param name="Action">What was done.</param>
/// <param name="Path">Path of the entry.</param>
/// <param name="From">Path it had before a move, or empty.</param>
/// <param name="At">When.</param>
internal sealed record SyncChange(SyncAction Action, string Path, string From, DateTimeOffset At);
