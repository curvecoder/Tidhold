using Microsoft.Extensions.Options;

namespace Tidhold.Server.Storage;

/// <summary>Creates the data directory on first run and stops the start when it cannot be written, naming the folder and the setting.</summary>
internal sealed class DataDirectoryStartupCheck(IOptions<StorageOptions> options) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var directory = options.Value.DataDirectory;
        try
        {
            Directory.CreateDirectory(directory);
            await DataDirectoryProbe.WriteAsync(directory, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Configuration boundary: the message names the folder and the setting so the administrator knows what to fix.
            throw new InvalidOperationException(
                $"The data directory '{directory}' set in {StorageOptions.SectionName}:DataDirectory cannot be created or written: {exception.Message}",
                exception);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
