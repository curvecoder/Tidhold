using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>What the pages ask of the desktop of the user.</summary>
internal interface IDesk
{
    /// <summary>Folder of the user, where the synchronised one is proposed.</summary>
    string HomeFolder { get; }

    /// <summary>Asks for a folder, or returns null when the user gives up.</summary>
    Task<string?> PickFolderAsync(string title);

    /// <summary>Asks for a file, or returns null when the user gives up.</summary>
    Task<string?> PickFileAsync(string title);

    /// <summary>What a folder of the computer holds, told from the folder to synchronise.</summary>
    Task<IReadOnlyList<KnownEntry>> ReadFolderAsync(string root, string path, SyncSettings settings);

    /// <summary>Opens a folder in the file manager.</summary>
    Task OpenFolderAsync(string folder);

    /// <summary>Whether the application starts with the session.</summary>
    bool StartsWithSession { get; set; }

    /// <summary>Shows the interface in a language, or in the one of the system when it is empty.</summary>
    void ShowIn(string language);

    void Quit();
}
