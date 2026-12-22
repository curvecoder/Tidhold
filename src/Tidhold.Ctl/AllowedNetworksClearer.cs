using System.Text;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>
/// Empties the allowed networks lists of the server, for an administrator locked out from a new address (ADR 0039).
/// tidholdctl does not open the database: it leaves a request file in the data folder and restarts the server, which empties
/// the lists at its start, through its own checks and security log, then deletes the file.
/// </summary>
internal sealed class AllowedNetworksClearer(IOptions<ReleasesOptions> options, IServiceControl service, IServerProbe probe, TextWriter output)
{
    /// <summary>
    /// Writes the request naming <paramref name="lists"/>, restarts the server, waits until it works again, then checks that it
    /// took the request.
    /// </summary>
    /// <param name="lists">The lists to empty.</param>
    /// <param name="cancellationToken">Stops the wait. The request then stays for the next start of the server.</param>
    /// <returns>True when the server started again and took the request.</returns>
    public async Task<bool> ClearAsync(NetworkLists lists, CancellationToken cancellationToken)
    {
        var request = options.Value.AllowedNetworksClearFile;
        if (!Directory.Exists(Path.GetDirectoryName(request)))
        {
            await output.WriteLineAsync($"The folder of {request} does not exist. Check Tidhold:Releases:AllowedNetworksClearFile.").ConfigureAwait(false);
            return false;
        }

        await WriteAsync(request, lists, cancellationToken).ConfigureAwait(false);
        if (await service.RunAsync(ServiceAction.Restart, cancellationToken).ConfigureAwait(false) is { } failure)
        {
            await output.WriteLineAsync($"The server could not be restarted: {failure} The request stays in {request} for its next start.").ConfigureAwait(false);
            return false;
        }

        var failed = await probe.CheckAsync(cancellationToken).ConfigureAwait(false);
        if (failed.Count > 0)
        {
            await output.WriteLineAsync($"The server is not working after its restart: {string.Join(' ', failed)}").ConfigureAwait(false);
            return false;
        }

        if (File.Exists(request))
        {
            await output.WriteLineAsync($"The server did not empty the lists and left {request}. Check its log.").ConfigureAwait(false);
            return false;
        }

        await output.WriteLineAsync("The allowed networks lists are empty. Every network reaches them again.").ConfigureAwait(false);
        return true;
    }

    // The data folder belongs to the server's account, and tidholdctl runs as root: a link planted at the request's place
    // must not make root write elsewhere. The old file or link is deleted, without following it, and the new file is created
    // only if nothing took its place meanwhile.
    private static async Task WriteAsync(string request, NetworkLists lists, CancellationToken cancellationToken)
    {
        File.Delete(request);
        var content = new StringBuilder();
        if (lists.HasFlag(NetworkLists.Administration))
        {
            content.Append("administration\n");
        }

        if (lists.HasFlag(NetworkLists.SignedInArea))
        {
            content.Append("signed-in-area\n");
        }

        var file = new FileStream(request, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using (file.ConfigureAwait(false))
        {
            await file.WriteAsync(Encoding.UTF8.GetBytes(content.ToString()), cancellationToken).ConfigureAwait(false);
        }
    }
}
