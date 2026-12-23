namespace Tidhold.Ctl;

/// <summary>Runs a program of the system, never through a shell.</summary>
internal interface ICommandRunner
{
    /// <summary>Runs <paramref name="command"/>: the program by its full path, then its arguments.</summary>
    /// <returns>The reason it failed, or null when it succeeded.</returns>
    Task<string?> RunAsync(IReadOnlyList<string> command, CancellationToken cancellationToken);
}
