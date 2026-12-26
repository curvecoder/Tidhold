using System.Runtime.Versioning;
using Tidhold.Sync.Profiles;
using Velopack.Locators;
using Velopack.Logging;

namespace Tidhold.Sync.Desktop.Desk;

/// <summary>
/// Keeps the updates of an AppImage in a folder of the user. The usual one is in /var/tmp, where another user of the
/// computer could change a package after it was checked (ADR 0060).
/// </summary>
/// <param name="folder">Folder only the user can open.</param>
[SupportedOSPlatform("linux")]
internal sealed class AppImageLocator(string folder) : LinuxVelopackLocator(new DefaultProcessImpl(NullVelopackLogger.Instance), NullVelopackLogger.Instance)
{
    public override string PackagesDir => Prepare(folder);

    public override string AppTempDir => Prepare(folder);

    private static string Prepare(string folder)
    {
        PasswordStore.CreateOwnerOnlyFolder(folder);
        return folder;
    }
}
