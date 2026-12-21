namespace Tidhold.Server.Previews;

/// <summary>
/// Reads what a sandboxed process left in its work folder (ADR 0018). That folder is hostile: a process taken over by a
/// crafted file may leave a link to the database, a named pipe that blocks the reader, or a file that fills the disk. Only
/// a regular file within the limit is copied, into a file the server creates itself, so nothing of the folder reaches the
/// cache.
/// </summary>
internal static class SandboxOutput
{
    private const int BufferBytes = 81_920;
    private const FileAttributes NotARegularFile = FileAttributes.ReparsePoint | FileAttributes.Directory | FileAttributes.Device;

    /// <summary>Copies <paramref name="output"/> into a new file <paramref name="copy"/>.</summary>
    /// <returns>False, leaving no copy, when the output is missing, is not a regular file, is empty or is over the limit.</returns>
    public static async Task<bool> CopyAsync(string output, string copy, long maximumBytes, CancellationToken cancellationToken)
    {
        var entry = new FileInfo(output);

        // FileInfo describes the entry itself, not what a link points to. A named pipe reports a length of zero: refusing
        // empty files keeps the server from opening one, which would block until something writes to it.
        if (!entry.Exists || entry.LinkTarget is not null || (entry.Attributes & NotARegularFile) != FileAttributes.None || entry.Length == 0 || entry.Length > maximumBytes)
        {
            return false;
        }

        var copied = false;
        try
        {
            copied = await CopyWithinLimitAsync(entry.FullName, copy, maximumBytes, cancellationToken).ConfigureAwait(false);
            return copied;
        }
        finally
        {
            if (!copied)
            {
                File.Delete(copy);
            }
        }
    }

    /// <summary>The text of <paramref name="output"/>, cut to <paramref name="maximumCharacters"/>. Empty when it is not a regular file.</summary>
    public static async Task<string> ReadTextAsync(string output, int maximumCharacters, CancellationToken cancellationToken)
    {
        var copy = output + "." + Guid.NewGuid().ToString("N") + ".read";
        if (!await CopyAsync(output, copy, (long)maximumCharacters * 4, cancellationToken).ConfigureAwait(false))
        {
            return string.Empty;
        }

        try
        {
            var text = await File.ReadAllTextAsync(copy, cancellationToken).ConfigureAwait(false);
            return text.Length > maximumCharacters ? text[..maximumCharacters] : text;
        }
        finally
        {
            File.Delete(copy);
        }
    }

    private static async Task<bool> CopyWithinLimitAsync(string output, string copy, long maximumBytes, CancellationToken cancellationToken)
    {
        var from = new FileStream(output, FileMode.Open, FileAccess.Read, FileShare.Read, BufferBytes, useAsync: true);
        await using (from.ConfigureAwait(false))
        {
            var to = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferBytes, useAsync: true);
            await using (to.ConfigureAwait(false))
            {
                var buffer = new byte[BufferBytes];
                long total = 0;
                int read;
                while ((read = await from.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
                {
                    total += read;
                    if (total > maximumBytes)
                    {
                        return false;
                    }

                    await to.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }

                return total > 0;
            }
        }
    }
}
