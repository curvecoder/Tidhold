namespace Tidhold.Ctl;

/// <summary>Checks the running server after a switch (ADR 0012).</summary>
internal interface IServerProbe
{
    /// <summary>Waits for /health/ready, then runs the smoke checks.</summary>
    /// <returns>The failed checks. Empty when the server works.</returns>
    Task<IReadOnlyList<string>> CheckAsync(CancellationToken cancellationToken);

    /// <summary>Asks /health/ready once.</summary>
    Task<bool> IsReadyAsync(CancellationToken cancellationToken);
}
