using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>
/// Gives a one-time link to take back an administrator account whose password or second factors are lost, or that someone
/// else took over (ADR 0040). tidholdctl makes the token and hands the server only its hash, so the link never sits in the
/// data folder, the database or the server's memory. At its start the server removes the account's password, second factors,
/// passkeys and app passwords, signs it out everywhere and stores the link.
/// </summary>
internal sealed class AdministratorRecoverer(IOptions<ReleasesOptions> options, IServiceControl service, IServerProbe probe, TextWriter output, TimeProvider clock)
{
    // 256 bits, as the server's own account links (ADR 0006).
    private const int TokenBytes = 32;

    // Identity refuses longer user names. A line break would let the name add a field to the request.
    private const int UserNameMaximumLength = 256;

    /// <summary>Asks the server to issue the link, restarts it, then prints the link.</summary>
    /// <param name="userName">The account to take back.</param>
    /// <param name="makeAdministrator">Whether to make the account an administrator if it is not one.</param>
    /// <param name="cancellationToken">Stops the wait. The request then stays for the next start of the server.</param>
    /// <returns>True when the server stored the link.</returns>
    public async Task<bool> RecoverAsync(string userName, bool makeAdministrator, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userName) || userName.Length > UserNameMaximumLength || userName.Any(char.IsControl))
        {
            await output.WriteLineAsync("Give the user name of the account to take back, as it is shown in the administration.").ConfigureAwait(false);
            return false;
        }

        var settings = options.Value;
        var token = RandomNumberGenerator.GetBytes(TokenBytes);
        var expiresAt = clock.GetUtcNow() + settings.RecoveryLinkLifetime;
        var content = string.Create(
            CultureInfo.InvariantCulture,
            $"user-name={userName}\nmake-administrator={(makeAdministrator ? "true" : "false")}\nexpires-at={expiresAt:O}\ntoken-hash={Base64Url.EncodeToString(SHA256.HashData(token))}\n");
        var request = new StartRequest(
            settings.AdministratorRecoveryRequestFile, $"{ReleasesOptions.SectionName}:AdministratorRecoveryRequestFile", content, "The server did not take the recovery.");
        if (!await new StartRequestSubmitter(service, probe, output).SubmitAsync(request, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var path = $"/#/link/{Base64Url.EncodeToString(token)}";
        await output.WriteLineAsync(string.Create(
            CultureInfo.InvariantCulture,
            $"The account {userName} was signed out everywhere. Its password, second factors, passkeys and app passwords were removed. Open this link before {expiresAt:yyyy-MM-dd HH:mm} UTC to choose a new password, then set up a second factor again:")).ConfigureAwait(false);
        if (settings.PublicAddress.Length > 0)
        {
            await output.WriteLineAsync(settings.PublicAddress.TrimEnd('/') + path).ConfigureAwait(false);
        }
        else
        {
            await output.WriteLineAsync($"<the address of your server>{path}").ConfigureAwait(false);
            await output.WriteLineAsync($"Put the address you open Tidhold with before it, or set {ReleasesOptions.SectionName}:PublicAddress.").ConfigureAwait(false);
        }

        await output.WriteLineAsync("The link works once. Anyone who has it can take the account, so do not send it by e-mail or chat.").ConfigureAwait(false);
        return true;
    }
}
