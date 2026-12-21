using System.Diagnostics;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Previews;

/// <summary>
/// Converts documents with LibreOffice in headless mode (ADR 0011). Each conversion gets its own folder holding a copy of the
/// document and a hardened profile, and LibreOffice gets none of the server's environment.
/// </summary>
internal sealed partial class LibreOfficeConverter(IOptions<PreviewsOptions> options, PreviewCache cache, ILogger<LibreOfficeConverter> logger) : IDocumentConverter
{
    // Variables LibreOffice needs to start. Everything else, settings given as environment variables included, stays with
    // the server.
    private static readonly string[] KeptVariables = ["PATH", "SystemRoot", "windir", "ComSpec", "LANG"];

    public async Task<bool> ConvertAsync(FileInfo source, string target, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var work = Directory.CreateDirectory(Path.Combine(cache.Root, PreviewCache.Work, Guid.NewGuid().ToString("N")));
        try
        {
            // A copy under a fixed name: LibreOffice never reads the user's folder, and the name cannot matter.
            var copy = Path.Combine(work.FullName, "document" + source.Extension.ToLowerInvariant());
            await CopyAsync(source, copy, cancellationToken).ConfigureAwait(false);
            LibreOfficeProfile.Write(Path.Combine(work.FullName, "profile"));
            if (!await RunAsync(settings, copy, work, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            return await KeepAsync(Path.Combine(work.FullName, "document.pdf"), target, settings, source.FullName, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Remove(work);
        }
    }

    /// <summary>
    /// Copies the PDF LibreOffice left into the cache. The conversion folder is hostile once a document has run in it
    /// (ADR 0018): only a regular PDF file within the limit is kept, copied into a file the server creates.
    /// </summary>
    private async Task<bool> KeepAsync(string output, string target, PreviewsOptions settings, string source, CancellationToken cancellationToken)
    {
        var length = new FileInfo(output) is { Exists: true } entry ? entry.Length : 0;
        if (length > settings.OutputMaximumBytes)
        {
            LogTooLarge(logger, source, length);
            return false;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
        var copy = target + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            if (!await SandboxOutput.CopyAsync(output, copy, settings.OutputMaximumBytes, cancellationToken).ConfigureAwait(false)
                || !await PdfSignature.MatchesAsync(copy, cancellationToken).ConfigureAwait(false))
            {
                LogNoOutput(logger, source);
                return false;
            }

            File.Move(copy, target, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(copy);
        }
    }

    private static async Task CopyAsync(FileInfo source, string copy, CancellationToken cancellationToken)
    {
        var from = new FileStream(source.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
        await using (from.ConfigureAwait(false))
        {
            var to = new FileStream(copy, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await using (to.ConfigureAwait(false))
            {
                await from.CopyToAsync(to, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<bool> RunAsync(PreviewsOptions settings, string document, DirectoryInfo work, CancellationToken cancellationToken)
    {
        var outcome = await TimedProcess.RunAsync(StartInformation(settings.LibreOfficePath, document, work), settings.ConversionTimeout, cancellationToken).ConfigureAwait(false);
        switch (outcome.State)
        {
            case TimedProcessState.NotStarted:
                LogCannotStart(logger, settings.LibreOfficePath, outcome.Error);
                return false;
            case TimedProcessState.TimedOut:
                LogTimedOut(logger, document, settings.ConversionTimeout);
                return false;
            default:
                // The exit code is not relied on: the caller checks that a PDF was written and that it is one.
                return true;
        }
    }

    private static ProcessStartInfo StartInformation(string program, string document, DirectoryInfo work)
    {
        // Arguments are passed one by one, never through a shell. The output folder comes just before the document, which
        // a sandboxing wrapper may rely on (docs/operations/previews.md).
        var start = new ProcessStartInfo(program) { WorkingDirectory = work.FullName };
        foreach (var argument in new[]
        {
            "--headless", "--norestore", "--nolockcheck", "--nodefault", "--nologo",
            $"-env:UserInstallation={new Uri(Path.Combine(work.FullName, "profile")).AbsoluteUri}",
            "--convert-to", "pdf", "--outdir", work.FullName, document,
        })
        {
            start.ArgumentList.Add(argument);
        }

        var kept = KeptVariables
            .Select(name => (Name: name, Value: Environment.GetEnvironmentVariable(name)))
            .Where(variable => variable.Value is not null)
            .ToList();
        start.Environment.Clear();
        foreach (var (name, value) in kept)
        {
            start.Environment[name] = value;
        }

        foreach (var name in new[] { "HOME", "TEMP", "TMP", "TMPDIR" })
        {
            start.Environment[name] = work.FullName;
        }

        return start;
    }

    private void Remove(DirectoryInfo work)
    {
        try
        {
            work.Delete(recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            LogLeftover(logger, work.FullName, exception.Message);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "LibreOffice could not be started from {Path}, set in Tidhold:Previews:LibreOfficePath: {Reason}")]
    private static partial void LogCannotStart(ILogger logger, string path, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "LibreOffice took longer than {Timeout} to convert {Path}. It was stopped.")]
    private static partial void LogTimedOut(ILogger logger, string path, TimeSpan timeout);

    [LoggerMessage(Level = LogLevel.Information, Message = "LibreOffice made no PDF from {Path}.")]
    private static partial void LogNoOutput(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The PDF made from {Path} has {Bytes} bytes, more than Tidhold:Previews:OutputMaximumBytes. It was dropped.")]
    private static partial void LogTooLarge(ILogger logger, string path, long bytes);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The conversion folder {Path} could not be removed: {Reason}")]
    private static partial void LogLeftover(ILogger logger, string path, string reason);
}
