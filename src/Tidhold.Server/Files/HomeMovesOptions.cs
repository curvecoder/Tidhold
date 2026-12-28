using Tidhold.Server.Settings;

namespace Tidhold.Server.Files;

/// <summary>Settings of the moves of a home between storage locations (ADR 0013).</summary>
internal sealed class HomeMovesOptions
{
    public const string SectionName = "Tidhold:HomeMoves";

    /// <summary>Size of the buffer used to copy and check each file.</summary>
    public int CopyBufferBytes { get; init; } = 1024 * 1024;

    /// <summary>Copies of the files changed since the previous pass before the move gives up.</summary>
    public int MaximumPasses { get; init; } = 3;

    /// <summary>Shortest time between two saves of a move's progress.</summary>
    [WaitedFor]
    public TimeSpan ProgressSaveInterval { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Most moves the administration lists, newest first.</summary>
    public int MaximumListedMoves { get; init; } = 50;
}
