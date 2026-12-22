using System.Text;

namespace Tidhold.Ctl;

/// <summary>
/// Leaves a request file for the server, restarts it, waits until it works again, then checks that it took the request
/// (ADR 0039, ADR 0040). tidholdctl does not open the database: the server applies the request through its own checks and
/// security log, then deletes the file.
/// </summary>
internal sealed class StartRequestSubmitter(IServiceControl service, IServerProbe probe, TextWriter output)
{
    /// <summary>Writes <paramref name="request"/>, restarts the server and checks the outcome.</summary>
    /// <param name="request">The request to leave.</param>
    /// <param name="cancellationToken">Stops the wait. The request then stays for the next start of the server.</param>
    /// <returns>True when the server started again and applied the request.</returns>
    public async Task<bool> SubmitAsync(StartRequest request, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(System.IO.Path.GetDirectoryName(request.Path)))
        {
            await output.WriteLineAsync($"The folder of {request.Path} does not exist. Check {request.SettingName}.").ConfigureAwait(false);
            return false;
        }

        // A refusal left from an earlier request would be taken for the answer to this one.
        File.Delete(request.RefusedPath);
        await WriteAsync(request, cancellationToken).ConfigureAwait(false);
        if (await service.RunAsync(ServiceAction.Restart, cancellationToken).ConfigureAwait(false) is { } failure)
        {
            await output.WriteLineAsync($"The server could not be restarted: {failure} The request stays in {request.Path} for its next start.").ConfigureAwait(false);
            return false;
        }

        var failed = await probe.CheckAsync(cancellationToken).ConfigureAwait(false);
        if (failed.Count > 0)
        {
            await output.WriteLineAsync($"The server is not working after its restart: {string.Join(' ', failed)}").ConfigureAwait(false);
            return false;
        }

        if (File.Exists(request.RefusedPath))
        {
            File.Delete(request.RefusedPath);
            await output.WriteLineAsync("The server refused the request. Its log says why: journalctl -u tidhold.").ConfigureAwait(false);
            return false;
        }

        if (File.Exists(request.Path))
        {
            await output.WriteLineAsync($"{request.NotTaken} It left {request.Path}. Check its log: journalctl -u tidhold.").ConfigureAwait(false);
            return false;
        }

        return true;
    }

    // The data folder belongs to the server's account, and tidholdctl runs as root: a link planted at the request's place
    // must not make root write elsewhere. The old file or link is deleted, without following it, and the new file is created
    // only if nothing took its place meanwhile. The server refuses a request that anyone but root can change (ADR 0040): the
    // file is created for root alone, which the umask cannot widen, then opened to reading once written. The server can still
    // delete it, since the folder is its own.
    private static async Task WriteAsync(StartRequest request, CancellationToken cancellationToken)
    {
        File.Delete(request.Path);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var file = new FileStream(request.Path, options);
        await using (file.ConfigureAwait(false))
        {
            await file.WriteAsync(Encoding.UTF8.GetBytes(request.Content), cancellationToken).ConfigureAwait(false);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(file.SafeFileHandle, StartRequest.FileMode);
            }
        }
    }
}
