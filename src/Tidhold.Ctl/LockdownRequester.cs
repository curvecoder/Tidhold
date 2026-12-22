using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>
/// Puts the server in lockdown, or lifts it, for a suspected compromise (ADR 0040). At its start the server signs everyone
/// out, revokes the app passwords and pending account links, suspends the public links and lets only administrators sign in,
/// until the lockdown is lifted.
/// </summary>
internal sealed class LockdownRequester(IOptions<ReleasesOptions> options, IServiceControl service, IServerProbe probe, TextWriter output)
{
    /// <summary>Asks the server to start the lockdown, or to lift it, and restarts it.</summary>
    /// <param name="start">True to start the lockdown, false to lift it.</param>
    /// <param name="cancellationToken">Stops the wait. The request then stays for the next start of the server.</param>
    /// <returns>True when the server started again and applied the request.</returns>
    public async Task<bool> RequestAsync(bool start, CancellationToken cancellationToken)
    {
        var request = new StartRequest(
            options.Value.LockdownRequestFile,
            $"{ReleasesOptions.SectionName}:LockdownRequestFile",
            start ? "start\n" : "lift\n",
            start ? "The server did not take the lockdown." : "The server did not take the end of the lockdown.");
        if (!await new StartRequestSubmitter(service, probe, output).SubmitAsync(request, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        await output.WriteLineAsync(start
            ? "The server is in lockdown. Everyone was signed out, app passwords and pending account links were revoked, and public links are suspended. Only administrators can sign in. Lift it from the administration, or with tidholdctl lockdown --lift."
            : "The lockdown is lifted. Everyone can sign in again, and public links work again.").ConfigureAwait(false);
        return true;
    }
}
