using Tidhold.Sync.Planning;

namespace Tidhold.Sync.Remote;

/// <summary>A folder or a file that someone shares with the account (ADR 0067).</summary>
/// <param name="Id">Names the share for as long as it exists, whatever its owner renames.</param>
/// <param name="Name">Name of the folder or of the file.</param>
/// <param name="Owner">Name of its owner.</param>
/// <param name="IsReadOnly">Whether the account may only receive its files.</param>
/// <param name="IsFile">Whether it is one file.</param>
public sealed record RemoteShare(Guid Id, string Name, string Owner, bool IsReadOnly, bool IsFile)
{
    /// <summary>The name the user is shown, the same as on a network drive.</summary>
    public string Label => $"{Name} ({Owner})";
}

/// <summary>What the account may do with the files of a link.</summary>
/// <param name="IsReadOnly">Whether nothing can be sent.</param>
/// <param name="OnlyFile">Name of the file, for a share of one file.</param>
internal sealed record ServerAccess(bool IsReadOnly = false, string? OnlyFile = null)
{
    /// <summary>Folders whose files the server keeps as they are.</summary>
    public LockedFolders Locked { get; init; } = LockedFolders.None;
}
