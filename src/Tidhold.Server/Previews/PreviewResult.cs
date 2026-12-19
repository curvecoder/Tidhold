namespace Tidhold.Server.Previews;

/// <summary>What became of a thumbnail or preview request.</summary>
internal enum PreviewOutcome
{
    Ready,
    Unsupported,
    Busy,
}

/// <summary>A thumbnail or preview request's outcome, with the file to send when it is ready.</summary>
internal sealed record PreviewResult(PreviewOutcome Outcome, string? Path = null)
{
    public static readonly PreviewResult Unsupported = new(PreviewOutcome.Unsupported);

    public static readonly PreviewResult Busy = new(PreviewOutcome.Busy);

    public static PreviewResult Ready(string path) => new(PreviewOutcome.Ready, path);
}
