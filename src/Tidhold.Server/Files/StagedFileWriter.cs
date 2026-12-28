namespace Tidhold.Server.Files;

/// <summary>
/// Writes the staged file of an upload and waits for the disk after every <paramref name="flushToDiskBytes"/>. A client on a
/// network faster than the disk otherwise fills the server's memory with pages that wait for the disk: on a server limited to
/// 512 MB with a 30 MB/s disk, two uploads of 64 MB at once got it stopped by the system for lack of memory (T37c).
/// </summary>
internal sealed class StagedFileWriter(FileStream target, long flushToDiskBytes)
{
    private long _sinceFlush;

    /// <summary>Times the written content was pushed to the disk.</summary>
    public int FlushesToDisk { get; private set; }

    public async Task WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        await target.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        _sinceFlush += data.Length;
        if (_sinceFlush < flushToDiskBytes)
        {
            return;
        }

        await FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Puts the last bytes on the disk. The file then takes the place of another one: a power cut soon after would leave an
    /// empty or short file where the client was told that all is saved.
    /// </summary>
    public Task CompleteAsync(CancellationToken cancellationToken) => _sinceFlush == 0 ? Task.CompletedTask : FlushAsync(cancellationToken);

    private async Task FlushAsync(CancellationToken cancellationToken)
    {
        _sinceFlush = 0;
        // Waiting for the disk is the point: the upload reads no more of the network until its pages are written, so the
        // memory it holds stays bounded. The system call has no asynchronous form, so it runs on a pool thread.
        await Task.Run(() => target.Flush(flushToDisk: true), cancellationToken).ConfigureAwait(false);
        FlushesToDisk++;
    }
}
