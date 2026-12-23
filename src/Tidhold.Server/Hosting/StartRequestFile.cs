namespace Tidhold.Server.Hosting;

/// <summary>
/// A request tidholdctl leaves in the data directory for the server to apply at its start (ADR 0039, ADR 0040). The server
/// deletes it once applied, and moves it aside with the <c>.refused</c> extension when it cannot apply it, so that tidholdctl
/// tells the operator to read the log and the same request is not tried again at every start.
/// </summary>
internal sealed partial class StartRequestFile(string path, IRequestFileAuthorCheck authors, ILogger logger)
{
    public string Path => path;

    /// <summary>
    /// The lines of the request, or null when there is none, it cannot be read, or it was not written by root. A request from
    /// anyone else is moved aside as refused.
    /// </summary>
    public Task<string[]?> ReadAsync(CancellationToken cancellationToken) => ReadAsync(long.MaxValue, string.Empty, cancellationToken);

    /// <summary>
    /// The lines of the request, as <see cref="ReadAsync(CancellationToken)"/> reads them, or null when the request is larger
    /// than <paramref name="maximumBytes"/>, which is then moved aside as refused with <paramref name="tooLarge"/> as reason.
    /// </summary>
    public async Task<string[]?> ReadAsync(long maximumBytes, string tooLarge, CancellationToken cancellationToken)
    {
        if (!File.Exists(path) && new FileInfo(path).LinkTarget is null)
        {
            return null;
        }

        string? refusal;
        string? tooLargeRefusal = null;
        List<string> lines = [];
        try
        {
            using var file = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            refusal = authors.Refusal(path, file);
            if (refusal is null && RandomAccess.GetLength(file) > maximumBytes)
            {
                tooLargeRefusal = tooLarge;
            }
            else if (refusal is null)
            {
                await ReadLinesAsync(file, lines, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The server still starts: refusing to start would shut the link pages and every account. tidholdctl sees the file
            // still there and says the request was not applied.
            LogUnreadable(exception, path);
            return null;
        }

        if (refusal is not null)
        {
            Refuse($"it was not written by root: {refusal}");
            return null;
        }

        if (tooLargeRefusal is not null)
        {
            Refuse(tooLargeRefusal);
            return null;
        }

        return [.. lines];
    }

    // Read from the handle that was checked, not from the path again, which the server's account could have replaced meanwhile.
    private static async Task ReadLinesAsync(Microsoft.Win32.SafeHandles.SafeFileHandle file, List<string> lines, CancellationToken cancellationToken)
    {
        var stream = new FileStream(file, FileAccess.Read);
        await using (stream.ConfigureAwait(false))
        {
            using var reader = new StreamReader(stream);
            while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                lines.Add(line);
            }
        }
    }

    /// <summary>Deletes the request once applied.</summary>
    public void Delete()
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The request was applied. Left in place, it is applied again at the next start, and tidholdctl reports it.
            LogNotDeleted(exception, path);
        }
    }

    /// <summary>Moves the request aside and logs why it was not applied.</summary>
    public void Refuse(string reason)
    {
        LogRefused(path, reason);
        try
        {
            File.Move(path, path + ".refused", overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left in place, the request is refused again at the next start with the same message, and tidholdctl reports it.
            LogNotDeleted(exception, path);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The request {Path} of tidholdctl could not be read.")]
    private partial void LogUnreadable(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "The request {Path} of tidholdctl could not be removed.")]
    private partial void LogNotDeleted(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "The request {Path} of tidholdctl was refused: {Reason}")]
    private partial void LogRefused(string path, string reason);
}
