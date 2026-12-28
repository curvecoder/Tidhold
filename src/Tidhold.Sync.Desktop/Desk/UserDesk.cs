using System.Globalization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Local;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Desk;

/// <summary>The desktop of the user, through the window.</summary>
/// <param name="window">Window that asks for a folder.</param>
/// <param name="session">Start with the session.</param>
/// <param name="showIn">Shows the interface in another language.</param>
/// <param name="quit">Ends the application.</param>
internal sealed class UserDesk(TopLevel window, SessionStart session, Action<CultureInfo> showIn, Action quit) : IDesk
{
    // Read at the start: showing in the language of a choice replaces the current one.
    private readonly CultureInfo _system = CultureInfo.InstalledUICulture;

    public string HomeFolder => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public bool StartsWithSession
    {
        get => session.IsOn;
        set => session.Set(value);
    }

    public async Task<string?> PickFolderAsync(string title)
    {
        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false }).ConfigureAwait(true);
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickFileAsync(string title)
    {
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false }).ConfigureAwait(true);
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    // Away from the thread of the window: a disk may take its time to wake up.
    public Task<IReadOnlyList<KnownEntry>> ReadFolderAsync(string root, string path, SyncSettings settings) =>
        Task.Run(() => LocalFolderReader.Read(root, path, LocalNames.Of(settings)), CancellationToken.None);

    public async Task OpenFolderAsync(string folder)
    {
        // A file left alone may be in Tidhold only: the folder that would hold it is then not here either.
        var place = folder;
        while (place is not null && !Directory.Exists(place))
        {
            place = Path.GetDirectoryName(place);
        }

        if (place is not null)
        {
            await window.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(place)).ConfigureAwait(true);
        }
    }

    public void ShowIn(string language) => showIn(language.Length > 0 ? CultureInfo.GetCultureInfo(language) : _system);

    public void Quit() => quit();
}
