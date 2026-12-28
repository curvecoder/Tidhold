using System.Globalization;
using Microsoft.Extensions.Options;
using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl.Nextcloud;

/// <summary>
/// The part of <c>tidholdctl import-nextcloud</c> that runs as the service account (ADR 0052): prints what the server did with
/// the import request, then copies the files the account owns in Nextcloud into its Tidhold home, with their dates. It runs again
/// without copying twice: a file already there with the same size and date is skipped, and a different file of the same name is
/// kept as it is in Tidhold and listed.
/// </summary>
internal sealed class NextcloudFileCopier(IOptions<MigrationOptions> options, IOptions<ReleasesOptions> releases, TextWriter output, NextcloudClientFactory clients)
{
    private const string TemporaryPrefix = ".tidhold-import-";

    private readonly MigrationOptions settings = options.Value;

    /// <summary>Prints the result of the server and copies the files.</summary>
    /// <param name="server">The Nextcloud and the account to read.</param>
    /// <param name="token">The token of the invitation link, printed when the server created the account.</param>
    /// <param name="cancellationToken">Stops the copy. A file being copied is not left half written.</param>
    /// <returns>True when the server applied the request and every file was read.</returns>
    public async Task<bool> CopyAsync(NextcloudServer server, string token, CancellationToken cancellationToken)
    {
        var resultPath = settings.NextcloudImportRequestFile + NextcloudImportResult.Extension;
        if (await ReadResultAsync(resultPath, cancellationToken).ConfigureAwait(false) is not { } result)
        {
            await output.WriteLineAsync($"The server left no readable result in {resultPath}: it did not apply the import. Check its log: journalctl -u tidhold.").ConfigureAwait(false);
            return false;
        }

        await PrintAccountAsync(result, token).ConfigureAwait(false);
        foreach (var collection in result.Collections)
        {
            await output.WriteLineAsync(Describe(collection)).ConfigureAwait(false);
        }

        var copy = new FileCopyReport { SpaceLeft = result.SpaceLeft ?? long.MaxValue };
        try
        {
            var account = await clients.Create(server).GetAccountAsync(cancellationToken).ConfigureAwait(false);
            await CopyTreeAsync(clients.Create(server), account.Id, result.Home, copy, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is NextcloudException or HttpRequestException || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            copy.Failed.Add(exception.Message);
        }

        await copy.PrintAsync(output).ConfigureAwait(false);
        File.Delete(resultPath);
        return copy.Failed.Count == 0;
    }

    private async Task<NextcloudImportResult?> ReadResultAsync(string path, CancellationToken cancellationToken)
    {
        // The service account writes the result and reads it here as the same account. The bound only keeps a wrong file from
        // filling the memory.
        var stream = NoFollowFile.OpenRegular(path, settings.MaximumRequestBytes);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        var content = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        return NextcloudImportResult.Parse(content.ReplaceLineEndings("\n").Split('\n'));
    }

    private async Task PrintAccountAsync(NextcloudImportResult result, string token)
    {
        if (!result.AccountCreated)
        {
            await output.WriteLineAsync("The Tidhold account already existed: its password and second factors are unchanged.").ConfigureAwait(false);
            return;
        }

        var expires = result.LinkExpiresAt is { } date ? date.UtcDateTime.ToString(" 'before' yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) : string.Empty;
        await output.WriteLineAsync($"The Tidhold account was created. Send its owner this link, to open{expires} to choose a password:").ConfigureAwait(false);
        var path = $"/#/link/{token}";
        var address = releases.Value.PublicAddress;
        await output.WriteLineAsync(address.Length > 0 ? address.TrimEnd('/') + path : path).ConfigureAwait(false);
        if (address.Length == 0)
        {
            await output.WriteLineAsync($"Put the address you open Tidhold with before it, or set {ReleasesOptions.SectionName}:PublicAddress.").ConfigureAwait(false);
        }

        await output.WriteLineAsync("The link works once. Anyone who has it can take the account, so hand it over yourself rather than by e-mail.").ConfigureAwait(false);
    }

    private static string Describe(ImportedCollection collection)
    {
        var kind = string.Equals(collection.Kind, "calendar", StringComparison.Ordinal) ? "Calendar" : "Address book";
        var line = string.Create(
            CultureInfo.InvariantCulture,
            $"{kind} {collection.Name}: {collection.Imported} imported, {collection.Updated} updated, {collection.Unchanged} unchanged, {collection.Refused} refused.");
        return collection.Note.Length == 0 ? line : $"{line} Stopped: {collection.Note}.";
    }

    // Folder by folder, without recursion, so a deep tree cannot exhaust the stack.
    private async Task CopyTreeAsync(NextcloudClient client, string accountId, string home, FileCopyReport report, CancellationToken cancellationToken)
    {
        var folders = new Queue<(string Remote, string Local, int Depth)>();
        folders.Enqueue((string.Empty, home, 0));
        while (folders.TryDequeue(out var folder))
        {
            foreach (var entry in await client.ListFolderAsync(accountId, folder.Remote, cancellationToken).ConfigureAwait(false))
            {
                var shown = folder.Remote.Length == 0 ? entry.Name : $"{folder.Remote}/{entry.Name}";
                if (Skip(entry, shown, report) is not { } name)
                {
                    continue;
                }

                var local = Path.Combine(folder.Local, name);
                if (IsLink(local))
                {
                    report.Skipped.Add($"{shown}: a link has that name in Tidhold, and it is not followed.");
                }
                else if (entry.IsFolder)
                {
                    EnterFolder(shown, local, folder.Depth + 1, folders, report);
                }
                else
                {
                    await CopyFileAsync(client, accountId, entry, shown, local, report, cancellationToken).ConfigureAwait(false);
                }
            }
        }
    }

    private static string? Skip(NextcloudEntry entry, string shown, FileCopyReport report)
    {
        if (entry.IsShared)
        {
            report.Skipped.Add($"{shown}: shared with the account or mounted in Nextcloud. Its owner imports it.");
            return null;
        }

        var name = PortableFileName.Read(entry.Name);
        if (name is null)
        {
            report.Skipped.Add($"{shown}: Tidhold refuses this name. Rename it in Nextcloud and run the import again.");
        }

        return name;
    }

    private void EnterFolder(string shown, string local, int depth, Queue<(string Remote, string Local, int Depth)> folders, FileCopyReport report)
    {
        if (depth > settings.MaximumFolderDepth)
        {
            report.Skipped.Add($"{shown}: deeper than {MigrationOptions.SectionName}:MaximumFolderDepth, so it is not copied.");
            return;
        }

        if (File.Exists(local))
        {
            report.Kept.Add($"{shown}: a file has that name in Tidhold, so the folder is not copied.");
            return;
        }

        Directory.CreateDirectory(local);
        folders.Enqueue((shown, local, depth));
    }

    private static async Task CopyFileAsync(
        NextcloudClient client, string accountId, NextcloudEntry entry, string shown, string local, FileCopyReport report, CancellationToken cancellationToken)
    {
        if (Directory.Exists(local))
        {
            report.Kept.Add($"{shown}: a folder has that name in Tidhold, so the file is not copied.");
            return;
        }

        if (File.Exists(local))
        {
            var existing = new FileInfo(local);
            if (existing.Length == entry.Length && SameSecond(existing.LastWriteTimeUtc, entry.Modified.UtcDateTime))
            {
                report.AlreadyThere++;
                return;
            }

            report.Kept.Add($"{shown}: kept as it is in Tidhold, which holds a different file of that name.");
            return;
        }

        if (report.SpaceLeft < entry.Length)
        {
            report.Skipped.Add($"{shown}: larger than the room the account's quota leaves.");
            return;
        }

        // Written under another name first, so a stopped copy never leaves a half file under the real name.
        var temporary = Path.Combine(Path.GetDirectoryName(local) ?? string.Empty, TemporaryPrefix + Guid.NewGuid().ToString("N"));
        try
        {
            var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await using (file.ConfigureAwait(false))
            {
                await client.CopyFileAsync(accountId, shown, file, entry.Length, cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporary, local, overwrite: false);
            report.SpaceLeft -= entry.Length;
            File.SetLastWriteTimeUtc(local, entry.Modified.UtcDateTime);
            report.Copied++;
        }
        catch (NextcloudException exception)
        {
            report.Failed.Add(exception.Message);
        }
        catch (IOException) when (File.Exists(local))
        {
            // A file of that name appeared during the copy, written in Tidhold meanwhile: it wins, as any file already there.
            report.Kept.Add($"{shown}: kept as it is in Tidhold, which holds a different file of that name.");
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException || (exception is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // The connection was lost, or the disk refused the file. The others are tried, and running the import again copies
            // what is missing.
            report.Failed.Add($"{shown}: {exception.Message}");
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    // Nextcloud gives dates to the second only.
    private static bool SameSecond(DateTime first, DateTime second) => first.Ticks / TimeSpan.TicksPerSecond == second.Ticks / TimeSpan.TicksPerSecond;

    // A link in the home could make the copy write outside it: it is reported, never followed.
    private static bool IsLink(string path) =>
        (Directory.Exists(path) ? new DirectoryInfo(path).LinkTarget : new FileInfo(path).LinkTarget) is not null;

    private sealed class FileCopyReport
    {
        public int Copied { get; set; }

        /// <summary>Bytes the account's quota still allows, as the server measured them before the copy.</summary>
        public long SpaceLeft { get; set; }

        public int AlreadyThere { get; set; }

        public List<string> Kept { get; } = [];

        public List<string> Skipped { get; } = [];

        public List<string> Failed { get; } = [];

        public async Task PrintAsync(TextWriter output)
        {
            foreach (var line in Kept.Concat(Skipped).Concat(Failed))
            {
                await output.WriteLineAsync(line).ConfigureAwait(false);
            }

            await output.WriteLineAsync(string.Create(
                CultureInfo.InvariantCulture,
                $"{Copied} files copied, {AlreadyThere} already there, {Kept.Count} kept as they were in Tidhold, {Skipped.Count} skipped, {Failed.Count} failed.")).ConfigureAwait(false);
        }
    }
}
