namespace Tidhold.Sync.Desktop.Link;

/// <summary>The updates of the application as the pages see them. Its members are used on the thread of the window.</summary>
internal interface IAppUpdates
{
    /// <summary>Raised when an update is ready.</summary>
    event EventHandler? Updated;

    /// <summary>Version that runs.</summary>
    string Version { get; }

    /// <summary>Whether this copy can update itself. One started from a build folder cannot.</summary>
    bool CanUpdate { get; }

    /// <summary>Version downloaded and checked, or null.</summary>
    string? ReadyVersion { get; }

    /// <summary>Whether the last installation failed. Cleared by the next one.</summary>
    bool HasFailed { get; }

    /// <summary>Looks for an update and downloads it. False when it could not be done, which the journal explains.</summary>
    Task<bool> CheckAsync(CancellationToken cancellationToken);

    /// <summary>Ends the application, installs the update and starts again. False when it could not, which the journal explains.</summary>
    Task<bool> InstallAsync(CancellationToken cancellationToken);
}
