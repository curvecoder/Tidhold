namespace Tidhold.Server.Storage;

/// <summary>Proves the data directory is writable by writing a file that the system deletes on close.</summary>
internal static class DataDirectoryProbe
{
    private static readonly byte[] ProbeContent = [0x54];

    public static async Task WriteAsync(string directory, CancellationToken cancellationToken)
    {
        var probePath = Path.Combine(directory, $".probe-{Guid.NewGuid():N}");

        // DeleteOnClose removes the probe even if the process stops between the write and an explicit delete.
        var stream = new FileStream(probePath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 1, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        await using (stream.ConfigureAwait(false))
        {
            await stream.WriteAsync(ProbeContent, cancellationToken).ConfigureAwait(false);
        }
    }
}
