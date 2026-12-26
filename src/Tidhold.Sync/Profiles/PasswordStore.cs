using FileForge.IO;

namespace Tidhold.Sync.Profiles;

/// <summary>Keeps the app password of a profile: DPAPI on Windows, the keyring of the session on Linux.</summary>
internal static class PasswordStore
{
    /// <summary>
    /// Opens the store. <c>IsProtected</c> is false on a Linux computer without a keyring, such as a server: the password is
    /// then in a file that only the user can read, which the caller must tell.
    /// </summary>
    public static async Task<(ISecretStore Store, bool IsProtected)> OpenAsync(string stateFolder, string profile, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows())
        {
            var keyring = new SecretServiceSecretStore(
                "Tidhold Sync", new Dictionary<string, string>(StringComparer.Ordinal) { ["application"] = "tidhold-sync", ["profile"] = profile });
            if (await keyring.IsAvailableAsync(cancellationToken).ConfigureAwait(false))
            {
                return (keyring, true);
            }
        }

        CreateOwnerOnlyFolder(stateFolder);
        return (new ProtectedFileStore(FileOf(stateFolder)), OperatingSystem.IsWindows());
    }

    /// <summary>
    /// Clears the password. False when it was kept in a keyring that does not answer now, and is thus still there.
    /// </summary>
    public static async Task<bool> ClearAsync(string stateFolder, string profile, CancellationToken cancellationToken)
    {
        var (store, _) = await OpenAsync(stateFolder, profile, cancellationToken).ConfigureAwait(false);
        var isWhereItWasKept = store is not ProtectedFileStore || File.Exists(FileOf(stateFolder));
        await store.ClearSecretAsync(cancellationToken).ConfigureAwait(false);
        return isWhereItWasKept;
    }

    private static string FileOf(string stateFolder) => Path.Combine(stateFolder, "password.dat");

    /// <summary>Creates a folder nobody else can open. On Windows, the folders of a user already are so.</summary>
    public static void CreateOwnerOnlyFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
