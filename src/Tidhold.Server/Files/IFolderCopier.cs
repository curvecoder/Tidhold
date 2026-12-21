namespace Tidhold.Server.Files;

/// <summary>Copies a folder tree into a staging folder, so the caller can check the copy before publishing it.</summary>
internal interface IFolderCopier
{
    /// <summary>Copies <paramref name="source"/> into <paramref name="staging"/>, reporting each block of bytes written.</summary>
    Task CopyAsync(string source, string staging, Action<long> progress, CancellationToken cancellationToken);
}
