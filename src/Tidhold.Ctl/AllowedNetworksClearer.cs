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
        var content = new StringBuilder();
        if (lists.HasFlag(NetworkLists.Administration))
        {
            content.Append("administration\n");
        }

        if (lists.HasFlag(NetworkLists.SignedInArea))
        {
            content.Append("signed-in-area\n");
        }

        var request = new StartRequest(
            options.Value.AllowedNetworksClearFile, $"{ReleasesOptions.SectionName}:AllowedNetworksClearFile", content.ToString(), "The server did not empty the lists.");
        if (!await new StartRequestSubmitter(service, probe, output).SubmitAsync(request, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await output.WriteLineAsync("The allowed networks lists are empty. Every network reaches them again.").ConfigureAwait(false);
        return true;
    }
}
