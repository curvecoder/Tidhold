using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Profiles;

/// <summary>A file left alone that the user knows about and no longer wants to be told of (ADR 0070).</summary>
/// <param name="Path">Path from the top of the linked folder.</param>
/// <param name="Kind">Name of the reason. Once left alone for another one, the file is told of again.</param>
/// <remarks>The reason is kept as a text: a version of the application that does not know it must still read the link.</remarks>
internal sealed record IgnoredProblem(string Path, string Kind)
{
    private const string Conflict = nameof(Conflict);

    public static IgnoredProblem Of(SyncProblem problem) => new(problem.Path, problem.Kind.ToString());

    /// <summary>A file kept twice, whose two versions the user wants to keep (ADR 0079).</summary>
    /// <param name="path">Path of the version set aside.</param>
    public static IgnoredProblem OfConflict(string path) => new(path, Conflict);
}
