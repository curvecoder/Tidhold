namespace Tidhold.Ctl.Backups;

/// <summary>Runs tidholdctl again as the service account, so that root never writes in the folders of that account.</summary>
internal interface IServiceAccountRunner
{
    /// <summary>Runs tidholdctl with <paramref name="arguments"/> and waits for it.</summary>
    /// <returns>Its exit code.</returns>
    Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken);
}
