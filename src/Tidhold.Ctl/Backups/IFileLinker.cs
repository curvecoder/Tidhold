namespace Tidhold.Ctl.Backups;

/// <summary>Makes a hard link, so that a file unchanged since the previous copy takes no room in the new one.</summary>
internal interface IFileLinker
{
    /// <summary>Gives <paramref name="existing"/> a second name, <paramref name="link"/>.</summary>
    /// <returns>False when the file system refuses, so that the caller copies the file instead.</returns>
    bool TryLink(string existing, string link);
}
