using Tidhold.Server.Files;

namespace Tidhold.Server.Dav;

/// <summary>
/// The partial copy of one COPY request, in the <c>.uploads</c> folder of the destination's storage location: written
/// there, checked, then moved into place in one step, or removed.
/// </summary>
internal sealed class CopyStaging(FileAccessGrant target, ILogger logger)
{
    public string Path { get; } = System.IO.Path.Combine(
        Directory.CreateDirectory(System.IO.Path.Combine(target.LocationRootPath, FileEndpoints.UploadsFolder)).FullName,
        $"{Guid.NewGuid():N}{FileEndpoints.PartialFileExtension}");

    public async Task CopyAsync(string source, bool isFolder, IFolderCopier copier, CancellationToken cancellationToken)
    {
        if (isFolder)
        {
            await copier.CopyAsync(source, Path, _ => { }, cancellationToken).ConfigureAwait(false);
            return;
        }

        var reader = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (reader.ConfigureAwait(false))
        {
            var writer = new FileStream(Path, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.Asynchronous);
            await using (writer.ConfigureAwait(false))
            {
                await reader.CopyToAsync(writer, cancellationToken).ConfigureAwait(false);
                await Task.Run(() => writer.Flush(flushToDisk: true), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Moves the copy to its destination, and null when done, else the answer for a name another request took meanwhile.</summary>
    public IResult? Publish(bool isFolder)
    {
        try
        {
            if (isFolder)
            {
                Directory.Move(Path, target.FullPath);
            }
            else
            {
                File.Move(Path, target.FullPath, overwrite: false);
            }

            return null;
        }
        catch (IOException exception) when (File.Exists(target.FullPath) || Directory.Exists(target.FullPath))
        {
            // Another request took the name between the checks and the move. This copy is refused and removed.
            logger.LogInformation(exception, "A copy to {Target} found the name taken", target.FullPath);
            return TypedResults.StatusCode(StatusCodes.Status412PreconditionFailed);
        }
    }

    /// <summary>Removes what is left of the copy: nothing once published, the partial copy otherwise.</summary>
    public void Remove()
    {
        if (Directory.Exists(Path))
        {
            FolderTreeRemover.Delete(Path);
        }

        File.Delete(Path);
    }
}
