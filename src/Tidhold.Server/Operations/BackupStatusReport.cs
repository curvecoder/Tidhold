using System.Text.RegularExpressions;

namespace Tidhold.Server.Operations;

/// <summary>
/// What <c>tidholdctl backup</c> leaves beside the database after each run (ADR 0050). The server reads it to show the last
/// backup and to raise an alert when it failed. It is never deleted by the server: it stays until the next backup replaces it.
/// </summary>
/// <param name="FinishedAt">When the backup ended.</param>
/// <param name="Result"><c>succeeded</c>, <c>failed</c> (nothing was kept) or <c>check-failed</c> (the copy is kept but did not pass its check).</param>
/// <param name="Copy">Name of the copy in the destination folder, null when no copy was kept.</param>
/// <param name="Destination">Folder of the copies. Shown to administrators only.</param>
/// <param name="SizeBytes">Size of the files in the copy, the unchanged ones linked from the previous copy included.</param>
/// <param name="CopiedBytes">Bytes written by this backup: the files new or changed since the previous copy.</param>
/// <param name="LastSuccessAt">When the last copy that passed its check was finished.</param>
/// <param name="Problem">Why the backup or its check failed. It names files and folders: administrators only see it.</param>
/// <param name="Problems">How many problems were met. Alerts and the status endpoint give this count, never the text.</param>
/// <param name="ScheduleOffAt">When <c>tidholdctl backup --disable</c> turned scheduled backups off, or null.</param>
internal sealed partial record BackupStatusReport(
    DateTimeOffset FinishedAt,
    string Result,
    string? Copy,
    string? Destination,
    long SizeBytes,
    long CopiedBytes,
    DateTimeOffset? LastSuccessAt,
    string? Problem,
    int Problems = 0,
    DateTimeOffset? ScheduleOffAt = null)
{
    /// <summary>File name shared with tidholdctl (<c>BackupStatusRecorder</c>), which writes it in the folder of the database.</summary>
    public const string FileName = "backup-status.json";

    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string CheckFailed = "check-failed";

    /// <summary>Largest status read. tidholdctl keeps at most twenty problems, a few kilobytes.</summary>
    public const long MaximumBytes = 64 * 1024;

    private const int MaximumTextLength = 8192;

    /// <summary>
    /// True when the status has the shape tidholdctl writes. The file sits in a folder the service can write, so its texts
    /// go into alerts and the administration only once they pass this check.
    /// </summary>
    public bool IsWellFormed() =>
        Result is Succeeded or Failed or CheckFailed
        && (Copy is null || CopyNameRegex().IsMatch(Copy))
        && (Destination?.Length ?? 0) <= MaximumTextLength
        && (Problem?.Length ?? 0) <= MaximumTextLength
        && SizeBytes >= 0
        && CopiedBytes >= 0
        && Problems >= 0;

    [GeneratedRegex("^[0-9]{8}-[0-9]{6}(-[0-9]{1,3})?$", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CopyNameRegex();
}

/// <summary>The status read, or why there is none: no backup has run yet, or the file cannot be read.</summary>
internal sealed record BackupStatusReading(BackupStatusReport? Report, bool Unreadable)
{
    public static readonly BackupStatusReading NoBackup = new(null, Unreadable: false);

    public static readonly BackupStatusReading Damaged = new(null, Unreadable: true);
}
