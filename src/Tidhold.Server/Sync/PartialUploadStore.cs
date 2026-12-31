using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Sync;

/// <summary>Lets one request at a time write an upload, so that two parts never mix in its file.</summary>
internal sealed class PartialUploadGate
{
    private readonly ConcurrentDictionary<Guid, bool> _busy = new();

    /// <summary>Takes the upload, or returns null while another request holds it. Dispose the result to give it back.</summary>
    public IDisposable? TryTake(Guid id) => _busy.TryAdd(id, true) ? new Hold(this, id) : null;

    private sealed class Hold(PartialUploadGate owner, Guid id) : IDisposable
    {
        public void Dispose() => owner._busy.TryRemove(id, out _);
    }
}

/// <summary>The uploads that arrive in parts: their rows, and their files on the disk of the home.</summary>
internal sealed partial class PartialUploadStore(
    TidholdDbContext database, PartialUploadGate gate, IOptions<SyncOptions> options, TimeProvider clock, ILogger<PartialUploadStore> logger)
{
    /// <summary>The upload <paramref name="id"/> of an account, or null.</summary>
    public Task<PartialUpload?> FindAsync(Guid ownerId, Guid id, CancellationToken cancellationToken) =>
        database.PartialUploads.FirstOrDefaultAsync(upload => upload.Id == id && upload.OwnerId == ownerId, cancellationToken);

    /// <summary>How many uploads of an account wait, and the bytes they will take once whole.</summary>
    public async Task<(int Count, long Bytes)> PendingAsync(Guid ownerId, CancellationToken cancellationToken)
    {
        var sizes = await database.PartialUploads.Where(upload => upload.OwnerId == ownerId).Select(upload => upload.Size).ToListAsync(cancellationToken).ConfigureAwait(false);
        return (sizes.Count, sizes.Sum());
    }

    public async Task<PartialUpload> CreateAsync(FileAccessGrant grant, string homePath, long size)
    {
        var upload = new PartialUpload
        {
            Id = Guid.CreateVersion7(),
            OwnerId = grant.OwnerId,
            LocationId = grant.LocationId,
            Path = homePath,
            Size = size,
            UpdatedAt = clock.GetUtcNow(),
        };
        database.PartialUploads.Add(upload);
        await database.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        return upload;
    }

    /// <summary>Notes that a part is on the disk. Call it only once the part was checked and flushed.</summary>
    public Task ReceivedAsync(PartialUpload upload, long received)
    {
        upload.Received = received;
        upload.UpdatedAt = clock.GetUtcNow();
        return database.SaveChangesAsync(CancellationToken.None);
    }

    /// <summary>Forgets an upload that was published or given up, and deletes what is left of its file.</summary>
    public async Task RemoveAsync(PartialUpload upload, string locationRoot)
    {
        await database.PartialUploads.Where(entry => entry.Id == upload.Id).ExecuteDeleteAsync(CancellationToken.None).ConfigureAwait(false);
        database.Entry(upload).State = EntityState.Detached;
        DeleteFile(upload.FileIn(locationRoot));
    }

    /// <summary>Forgets an upload whose file is out of reach. The next pass deletes that file, which has no row any more.</summary>
    public Task ForgetAsync(PartialUpload upload)
    {
        database.Entry(upload).State = EntityState.Detached;
        return database.PartialUploads.Where(entry => entry.Id == upload.Id).ExecuteDeleteAsync(CancellationToken.None);
    }

    /// <summary>Deletes the uploads left alone for longer than their lifetime, and the files whose row is gone.</summary>
    public async Task PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        // The files are listed before the rows are read: one that has no row was not just begun, since its row comes first.
        var locations = await database.StorageLocations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var files = locations.Where(StorageLocationCatalog.IsAvailable)
            .Select(location => Path.Combine(location.RootPath, FileEndpoints.UploadsFolder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*" + PartialUpload.FileExtension))
            .ToList();
        await RemoveExpiredRowsAsync(cancellationToken).ConfigureAwait(false);
        await RemoveEmptyRowsAsync(locations, cancellationToken).ConfigureAwait(false);
        var kept = await database.PartialUploads.Select(upload => upload.Id).ToHashSetAsync(cancellationToken).ConfigureAwait(false);
        foreach (var file in files.Where(file => !Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var id) || !kept.Contains(id)))
        {
            DeleteFile(file);
        }
    }

    private async Task RemoveExpiredRowsAsync(CancellationToken cancellationToken)
    {
        var expiry = clock.GetUtcNow() - options.Value.PendingUploadLifetime;
        foreach (var id in await database.PartialUploads.Where(upload => upload.UpdatedAt < expiry).Select(upload => upload.Id).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            // A part that arrives now keeps the upload alive: the next pass looks at it again.
            using var hold = gate.TryTake(id);
            if (hold is not null)
            {
                await database.PartialUploads.Where(upload => upload.Id == id && upload.UpdatedAt < expiry).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // The server stopped once the file was in its place: the row would go on using the quota until it expires.
    private async Task RemoveEmptyRowsAsync(IReadOnlyList<StorageLocation> locations, CancellationToken cancellationToken)
    {
        foreach (var upload in await database.PartialUploads.AsNoTracking().Where(upload => upload.Received > 0).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            // On a disk that is away, the file may well be there. Held, the upload is being written or published.
            using var hold = gate.TryTake(upload.Id);
            if (hold is not null && locations.FirstOrDefault(location => location.Id == upload.LocationId) is { } location && !File.Exists(upload.FileIn(location.RootPath)) && StorageLocationCatalog.IsAvailable(location))
            {
                await database.PartialUploads.Where(entry => entry.Id == upload.Id).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private void DeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Only disk space is lost, and only until the next pass, which finds a file without a row.
            LogFileKept(exception, path);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The waiting upload {Path} could not be deleted. The next pass tries again.")]
    private partial void LogFileKept(Exception exception, string path);
}
