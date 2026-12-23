using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl.Nextcloud;

/// <summary>
/// The part of <c>tidholdctl import-nextcloud</c> that runs as root (ADR 0052): reads the account and the calendars and
/// address books it owns in Nextcloud, then leaves the server a request to create the Tidhold account with an invitation link
/// and to import them. tidholdctl does not open the database, and makes the link itself so the server only keeps its hash.
/// </summary>
internal sealed class NextcloudImporter(
    IOptions<MigrationOptions> options, IServiceControl service, IServerProbe probe, TextWriter output, TimeProvider clock, NextcloudClientFactory clients)
{
    private const int PrintedNameLength = 256;

    // 256 bits, as the server's own account links (ADR 0006).
    private const int TokenBytes = 32;

    // The longest user name the server accepts (the column of ASP.NET Core Identity).
    private const int MaximumUserNameLength = 256;

    private const string SettingName = MigrationOptions.SectionName + ":NextcloudImportRequestFile";

    private readonly MigrationOptions settings = options.Value;

    /// <summary>Asks the server to create or fill the account and to import its calendars and address books.</summary>
    /// <param name="server">The Nextcloud and the account to read.</param>
    /// <param name="into">The Tidhold account to fill, or null for the name the account has in Nextcloud.</param>
    /// <param name="cancellationToken">Stops the import.</param>
    /// <returns>The token of the invitation link, which the copy of the files hands on, or null when nothing was asked.</returns>
    public async Task<string?> RequestAsync(NextcloudServer server, string? into, CancellationToken cancellationToken)
    {
        if (into is not null && !IsUserName(into))
        {
            await output.WriteLineAsync($"This cannot be a user name: it must hold 1 to {MaximumUserNameLength} characters, without control characters.").ConfigureAwait(false);
            return null;
        }

        var client = clients.Create(server);
        try
        {
            var account = await client.GetAccountAsync(cancellationToken).ConfigureAwait(false);

            // Nextcloud names the account it signed in: one that names another could choose which Tidhold account is filled.
            if (!string.Equals(account.Id, server.UserName, StringComparison.OrdinalIgnoreCase))
            {
                await output.WriteLineAsync($"Nextcloud answered for the account {Printable(account.Id)}, not {server.UserName}. Nothing was imported.").ConfigureAwait(false);
                return null;
            }

            var userName = into ?? account.Id;
            if (!IsUserName(userName))
            {
                await output.WriteLineAsync("The name of the Nextcloud account cannot be a Tidhold user name. Choose one with --into.").ConfigureAwait(false);
                return null;
            }

            var token = RandomNumberGenerator.GetBytes(TokenBytes);
            var request = new StringBuilder()
                .Append(CultureInfo.InvariantCulture, $"user-name={userName}\n")
                .Append(CultureInfo.InvariantCulture, $"display-name={Encode(account.DisplayName)}\n")
                .Append(CultureInfo.InvariantCulture, $"email={Encode(account.Email)}\n")
                .Append(CultureInfo.InvariantCulture, $"expires-at={clock.GetUtcNow() + settings.InvitationLinkLifetime:O}\n")
                .Append(CultureInfo.InvariantCulture, $"token-hash={Base64Url.EncodeToString(SHA256.HashData(token))}\n");
            await AddCollectionsAsync(client, account, request, cancellationToken).ConfigureAwait(false);

            // A result left by an earlier import would be taken for the answer to this one.
            File.Delete(settings.NextcloudImportRequestFile + NextcloudImportResult.Extension);
            var submitted = await new StartRequestSubmitter(service, probe, output).SubmitAsync(
                new StartRequest(settings.NextcloudImportRequestFile, SettingName, request.ToString(), "The server started without reading the import request."),
                cancellationToken).ConfigureAwait(false);
            return submitted ? Base64Url.EncodeToString(token) : null;
        }
        catch (Exception exception) when (exception is NextcloudException or HttpRequestException || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            await output.WriteLineAsync($"Nothing was imported. {exception.Message}").ConfigureAwait(false);
            return null;
        }
    }

    private async Task AddCollectionsAsync(NextcloudClient client, NextcloudAccount account, StringBuilder request, CancellationToken cancellationToken)
    {
        foreach (var collection in await client.ListCollectionsAsync(account.Id, cancellationToken).ConfigureAwait(false))
        {
            // Base64 makes 4 bytes of every 3, and the line also carries the name and the color.
            var left = settings.MaximumRequestBytes - Encoding.UTF8.GetByteCount(request.ToString());
            var export = left > 0 ? await client.ExportAsync(collection, left * 3 / 4, cancellationToken).ConfigureAwait(false) : null;
            var line = export is null ? null : LineOf(collection, export);
            if (line is null || Encoding.UTF8.GetByteCount(line) > left)
            {
                await output.WriteLineAsync(
                    $"{collection.Name} is left out: the request would pass {MigrationOptions.SectionName}:MaximumRequestBytes. Export it from Nextcloud and import it in Tidhold, or raise that setting on both sides.").ConfigureAwait(false);
                continue;
            }

            request.Append(line);
        }
    }

    private static string LineOf(NextcloudCollectionInfo collection, byte[] export) => collection.Kind == NextcloudCollectionKind.Calendar
        ? $"calendar={Encode(collection.Name)},{Encode(collection.Color)},{Base64Url.EncodeToString(export)}\n"
        : $"address-book={Encode(collection.Name)},{Base64Url.EncodeToString(export)}\n";

    // The request holds one field per line: a name that held a line break would add a field of its own.
    private static bool IsUserName(string name) =>
        name.Length is > 0 and <= MaximumUserNameLength && !name.Any(char.IsControl) && !string.IsNullOrWhiteSpace(name);

    // A name chosen by Nextcloud, shown without the characters that could change what the terminal shows.
    private static string Printable(string text) => string.Concat(text.Where(character => !char.IsControl(character)).Take(PrintedNameLength));

    private static string Encode(string text) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(text));
}
