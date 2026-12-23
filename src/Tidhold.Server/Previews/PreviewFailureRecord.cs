namespace Tidhold.Server.Previews;

/// <summary>
/// Keeps the last thumbnail or document preview that failed for a reason of the server, so that the administration
/// diagnostics give that reason without a look at the journal (ADR 0051). A file the helper cannot read is not recorded:
/// a broken photo says nothing about the server.
/// </summary>
internal sealed class PreviewFailureRecord(TimeProvider clock)
{
    /// <summary>Kind of a failed document preview.</summary>
    public const string Document = "document";

    /// <summary>Kind of a failed thumbnail.</summary>
    public const string Thumbnail = "thumbnail";

    private PreviewFailure? _last;

    /// <summary>The last failure since the server started, or null.</summary>
    public PreviewFailure? Last => Volatile.Read(ref _last);

    /// <summary>
    /// Records a failure. The reason comes from the helper's error output, which only ever names the copy under a fixed name
    /// in a conversion folder, never the user's file.
    /// </summary>
    public void Record(string kind, string reason) =>
        Volatile.Write(ref _last, new PreviewFailure(clock.GetUtcNow(), kind, reason.Trim()));
}

/// <summary>A thumbnail or document preview that failed: when, which kind, and the reason the helper gave.</summary>
internal sealed record PreviewFailure(DateTimeOffset At, string Kind, string Reason);
