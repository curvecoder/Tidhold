namespace Tidhold.Server.Operations;

/// <summary>
/// What tidholdctl leaves beside the database when an update did not start and it returned to the previous release; the
/// server reads it at start, sends an alert and deletes it (ADR 0023).
/// </summary>
internal sealed record UpdateFailureReport(string? FailedVersion, string? RunningVersion, DateTimeOffset At)
{
    /// <summary>File name shared with tidholdctl (<c>UpdateFailureRecorder</c>), which writes it in the folder of the database.</summary>
    public const string FileName = "update-failure.json";

    /// <summary>Largest report read; tidholdctl writes about a hundred bytes.</summary>
    public const long MaximumBytes = 4096;

    /// <summary>
    /// True for a release number such as <c>0.5.0</c> or <c>1.0.0-rc.1</c>. The file sits in a folder the service can
    /// write, so its content goes into alerts and logs only once it looks like a version.
    /// </summary>
    public static bool IsVersion(string? value) =>
        !string.IsNullOrEmpty(value) && value.Length <= 64 && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '+');
}
