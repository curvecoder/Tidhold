using System.IO.Compression;

namespace Tidhold.Sync.Desktop.Desk;

/// <summary>Replaces an AppImage by the one of a package.</summary>
internal static class AppImageFile
{
    /// <summary>File of the AppImage that runs, or null when the program was started another way.</summary>
    public static string? Running => Find(Environment.GetEnvironmentVariable("APPIMAGE"), Environment.GetEnvironmentVariable("APPDIR"), Environment.ProcessPath);

    /// <summary>Every program started from an AppImage inherits its variables. They are about this one only when it runs from that folder.</summary>
    internal static string? Find(string? appImage, string? folder, string? program) =>
        appImage is { Length: > 0 } && folder is { Length: > 0 } && program?.StartsWith(folder.TrimEnd('/') + '/', StringComparison.Ordinal) == true ? appImage : null;

    /// <summary>Puts the new file in place in one step. The one that runs goes on with what it opened.</summary>
    /// <exception cref="InvalidDataException">The package holds no AppImage.</exception>
    public static async Task ReplaceAsync(string package, string appImage, CancellationToken cancellationToken)
    {
        var archive = await ZipFile.OpenReadAsync(package, cancellationToken).ConfigureAwait(false);
        await using (archive.ConfigureAwait(false))
        {
            var entry = archive.Entries.SingleOrDefault(file => file.FullName.StartsWith("lib/", StringComparison.Ordinal) && file.Name.EndsWith(".AppImage", StringComparison.Ordinal))
                ?? throw new InvalidDataException($"{package} holds no AppImage.");

            // Beside the old one: a move within a disk cannot stop half way.
            var next = $"{appImage}.{Guid.NewGuid():N}";
            try
            {
                await entry.ExtractToFileAsync(next, overwrite: true, cancellationToken).ConfigureAwait(false);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(next, File.GetUnixFileMode(appImage) | UnixFileMode.UserExecute);
                }

                File.Move(next, appImage, overwrite: true);
            }
            finally
            {
                File.Delete(next);
            }
        }
    }
}
