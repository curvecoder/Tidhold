namespace Tidhold.Ctl.Backups;

/// <summary>
/// The outcome of the last backup, which tidholdctl leaves in the server's data folder for the server to show and raise as
/// an alert (ADR 0050). The server's <c>BackupStatusReport</c> reads the same fields.
/// </summary>
/// <param name="Result">One of <see cref="Succeeded"/>, <see cref="Failed"/> or <see cref="CheckFailed"/>.</param>
/// <param name="Copy">Name of the copy written, null when none was.</param>
/// <param name="SizeBytes">Bytes of the files the copy holds, linked ones included.</param>
/// <param name="CopiedBytes">Bytes written for this copy, the files linked from the previous one excluded.</param>
/// <param name="LastSuccessAt">When the last copy that passed its check was finished, kept across failures.</param>
/// <param name="Problem">Why the backup or its check failed, null when it succeeded. It names files and folders, so the server
/// shows it to administrators only.</param>
/// <param name="Problems">How many problems were met, the ones left out of <paramref name="Problem"/> included. The server
/// puts this count, never the text, in its alerts and its status.</param>
/// <param name="ScheduleOffAt">When the administrator turned scheduled backups off, or null. The server then no longer warns
/// about the backups made before, nor that the last one is old.</param>
internal sealed record BackupStatus(
    DateTimeOffset FinishedAt,
    string Result,
    string? Copy,
    string Destination,
    long SizeBytes,
    long CopiedBytes,
    DateTimeOffset? LastSuccessAt,
    string? Problem,
    int Problems,
    DateTimeOffset? ScheduleOffAt = null)
{
    /// <summary>File name shared with the server, which looks for it in its data folder.</summary>
    public const string FileName = "backup-status.json";

    public const string Succeeded = "succeeded";

    public const string Failed = "failed";

    public const string CheckFailed = "check-failed";
}
