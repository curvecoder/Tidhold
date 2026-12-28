using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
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
                await AdoptAsync(keyring, stateFolder, cancellationToken).ConfigureAwait(false);
                return (keyring, true);
            }
        }

        CreateOwnerOnlyFolder(stateFolder);
        return (new ProtectedFileStore(FileOf(stateFolder)), OperatingSystem.IsWindows());
    }

    /// <summary>
    /// Takes into the keyring the password kept in a file while there was none, as after the first start of a desktop on what
    /// was a server. The file goes as soon as a keyring has the password: one that is there was written after what the keyring
    /// holds, as with <c>tidhold-sync password</c> over SSH.
    /// </summary>
    public static async Task AdoptAsync(ISecretStore keyring, string stateFolder, CancellationToken cancellationToken)
    {
        if (File.Exists(FileOf(stateFolder))
            && await new ProtectedFileStore(FileOf(stateFolder)).ReadSecretAsync(cancellationToken).ConfigureAwait(false) is { Length: > 0 } password)
        {
            await KeepAsync(keyring, stateFolder, password, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Keeps the password. Once a keyring has it, the file of a time without keyring goes: it would stay readable, and an old
    /// password with it.
    /// </summary>
    public static async Task KeepAsync(ISecretStore store, string stateFolder, string password, CancellationToken cancellationToken)
    {
        await store.WriteSecretAsync(password, cancellationToken).ConfigureAwait(false);
        if (store is not ProtectedFileStore)
        {
            File.Delete(FileOf(stateFolder));
        }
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

    private static string FileOf(string stateFolder) => Path.Combine(stateFolder, StateFiles.Password);

    /// <summary>
    /// Creates a folder nobody else can open. On Windows, a new folder outside those of the user would be open to every
    /// user of the computer, who could then change what the client remembers. One that already holds files is left as it is.
    /// </summary>
    public static void CreateOwnerOnlyFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            var place = new DirectoryInfo(folder);
            if (!place.Exists)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(place.FullName) ?? folder);
                place.Create(OwnerOnly());
            }
            else if (!place.EnumerateFileSystemInfos().Any())
            {
                place.SetAccessControl(OwnerOnly());
            }
        }
        else
        {
            Directory.CreateDirectory(folder);
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [SupportedOSPlatform("windows")]
    private static DirectorySecurity OwnerOnly()
    {
        using var user = WindowsIdentity.GetCurrent();
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        IdentityReference[] allowed =
        [
            user.User ?? throw new InvalidOperationException("The session has no user."),
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
        ];
        foreach (var who in allowed)
        {
            security.AddAccessRule(new FileSystemAccessRule(
                who, FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        }

        return security;
    }
}
