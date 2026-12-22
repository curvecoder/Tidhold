namespace Tidhold.Server.Storage;

/// <summary>Reads the space left on the disk that holds a directory.</summary>
internal interface IFreeSpaceReader
{
    /// <summary>Returns the bytes available to the server on the disk of <paramref name="directory"/>.</summary>
    /// <param name="directory">A directory on the disk to inspect.</param>
    /// <returns>The available bytes, or null when the system cannot tell.</returns>
    long? GetAvailableBytes(string directory);

    /// <summary>Returns the size of the disk of <paramref name="directory"/>, or null when the system cannot tell.</summary>
    /// <param name="directory">A directory on the disk to inspect.</param>
    long? GetTotalBytes(string directory) => null;
}
