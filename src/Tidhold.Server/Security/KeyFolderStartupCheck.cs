using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Security;

/// <summary>
/// Stops the start when the keys folder cannot be written. Otherwise the server would start and pass its health checks,
/// and then refuse every sign-in and every form when it first needs a key (ADR 0016).
/// </summary>
internal sealed class KeyFolderStartupCheck(IOptions<KeyStorageOptions> keys, IOptions<StorageOptions> storage) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var folder = KeyStorageRegistration.FolderOf(keys.Value, storage.Value);
        try
        {
            CreateClosedFolder(folder);
            await DataDirectoryProbe.WriteAsync(folder, cancellationToken).ConfigureAwait(false);
            RefuseOpenFolder(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Configuration boundary: the message names the folder and the setting so the administrator knows what to fix.
            throw new InvalidOperationException(
                $"The keys folder '{folder}' set by {KeyStorageOptions.SectionName}:KeysDirectory cannot be created or written: {exception.Message}",
                exception);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // Created for the service account only, whatever the umask: systemd sets 0027, but a server started another way
    // would otherwise make the folder readable by everyone and then refuse it.
    private static void CreateClosedFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            return;
        }

        Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    // On Linux the keys are stored unencrypted (ADR 0016): an account that reads them can forge sign-in cookies.
    private static void RefuseOpenFolder(string folder)
    {
        const UnixFileMode Others = UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if (OperatingSystem.IsWindows() || (File.GetUnixFileMode(folder) & Others) == UnixFileMode.None)
        {
            return;
        }

        throw new InvalidOperationException(
            $"The keys folder '{folder}' set by {KeyStorageOptions.SectionName}:KeysDirectory can be opened by other accounts: run chmod o-rwx on it.");
    }
}
