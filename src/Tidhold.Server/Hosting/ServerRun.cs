using Tidhold.Server.Settings;

namespace Tidhold.Server.Hosting;

/// <summary>Runs the server until it stops, and tells the service manager why it stopped.</summary>
internal static class ServerRun
{
    private const int WorkerFailed = 1;

    /// <summary>
    /// Returns the exit code of the process. systemd starts the server again on a failure only: a restart asked for in the
    /// administration, or a background task that failed and stopped the host, must not look like an ordinary stop.
    /// </summary>
    public static async Task<int> UntilStoppedAsync(WebApplication app)
    {
        // Not RunAsync: it disposes the host when the start fails, and the test host then reads a disposed container instead of
        // reporting the setting or folder that stopped the start. The process exits on that exception either way.
        await app.StartAsync().ConfigureAwait(false);
        await app.WaitForShutdownAsync().ConfigureAwait(false);
        var hasFailedWorker = app.Services.GetServices<IHostedService>().OfType<BackgroundService>().Any(worker => worker.ExecuteTask is { IsFaulted: true });
        var asked = app.Services.GetRequiredService<IServerRestart>().ExitCode;
        await app.DisposeAsync().ConfigureAwait(false);
        return asked == 0 && hasFailedWorker ? WorkerFailed : asked;
    }
}
