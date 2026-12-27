using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Previews;

/// <summary>How a run of the thumbnail process ended.</summary>
internal enum ThumbnailRun
{
    /// <summary>The process says it wrote a thumbnail.</summary>
    Made,

    /// <summary>The process ran and made none of this image.</summary>
    Refused,

    /// <summary>The process, or its sandbox, could not work, whatever the image.</summary>
    Unavailable,
}

/// <summary>
/// Starts the thumbnail process (ADR 0018): the server's own program in thumbnail mode, through the sandbox wrapper set in
/// <c>Tidhold:Thumbnails:SandboxCommand</c> when there is one, with none of the server's environment.
/// </summary>
internal sealed partial class ThumbnailProcess(IOptions<ThumbnailsOptions> options, PreviewFailureRecord failures, ILogger<ThumbnailProcess> logger)
{
    // Variables the .NET runtime needs to start. Everything else, settings given as environment variables included, stays
    // with the server.
    private static readonly string[] KeptVariables = ["PATH", "SystemRoot", "windir", "LANG", "DOTNET_ROOT"];

    /// <summary>The server program: the release ships no other one, and this argument starts it in thumbnail mode.</summary>
    private static readonly string ServerProgram =
        Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "Tidhold.Server.exe" : "Tidhold.Server");

    /// <summary>Makes the thumbnail of the image copied into <paramref name="work"/>.</summary>
    public async Task<ThumbnailRun> RunAsync(string work, string source, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var start = StartInformation(settings.SandboxCommand, work);
        var outcome = await TimedProcess.RunAsync(start, settings.Timeout, cancellationToken).ConfigureAwait(false);
        var reason = string.Join(' ', outcome.Error, await SandboxOutput.ReadTextAsync(Path.Combine(work, ThumbnailWorker.ErrorName), TimedProcess.KeptErrorCharacters, cancellationToken).ConfigureAwait(false)).Trim();
        switch (outcome.State)
        {
            case TimedProcessState.NotStarted:
                LogCannotStart(logger, start.FileName, outcome.Error);
                failures.Record(PreviewFailureRecord.Thumbnail, $"The thumbnail process could not be started with {start.FileName}: {outcome.Error}");
                return ThumbnailRun.Unavailable;
            case TimedProcessState.TimedOut:
                LogTimedOut(logger, source, settings.Timeout);
                failures.Record(PreviewFailureRecord.Thumbnail, string.Create(CultureInfo.InvariantCulture, $"The thumbnail process took longer than {settings.Timeout}, set in Tidhold:Thumbnails:Timeout."));
                return ThumbnailRun.Refused;
            case TimedProcessState.Exited when outcome.ExitCode == ThumbnailWorker.Made:
                return ThumbnailRun.Made;
            case TimedProcessState.Exited when outcome.ExitCode == ThumbnailWorker.Unsupported:
                LogUnreadable(logger, source, reason);
                return ThumbnailRun.Refused;
            default:
                LogFailed(logger, source, outcome.ExitCode, reason);
                failures.Record(PreviewFailureRecord.Thumbnail, string.Create(CultureInfo.InvariantCulture, $"The thumbnail process failed with exit code {outcome.ExitCode}: {reason}"));

                // A process that ran and then crashed was brought down by the image, and would be again.
                return outcome.ExitCode != ThumbnailWorker.Failed && File.Exists(Path.Combine(work, ThumbnailWorker.StartedName))
                    ? ThumbnailRun.Refused
                    : ThumbnailRun.Unavailable;
        }
    }

    private static ProcessStartInfo StartInformation(string sandbox, string work)
    {
        // Arguments are passed one by one, never through a shell. The folder comes last, which the sandbox wrapper relies on
        // (deploy/thumbnails/tidhold-thumbnail).
        var start = string.IsNullOrWhiteSpace(sandbox) ? new ProcessStartInfo(ServerProgram) : new ProcessStartInfo(sandbox);
        if (!string.IsNullOrWhiteSpace(sandbox))
        {
            start.ArgumentList.Add(ServerProgram);
        }

        start.ArgumentList.Add(ThumbnailWorker.Argument);
        start.ArgumentList.Add(work);
        start.WorkingDirectory = work;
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
            start.Environment[name] = work;
        }

        // No diagnostics socket: the process has nothing to debug and nothing else to talk to.
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        start.Environment["DOTNET_gcServer"] = "0";
        return start;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The thumbnail process could not be started with {Program}: {Reason}")]
    private static partial void LogCannotStart(ILogger logger, string program, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The thumbnail of {Path} took longer than {Timeout}, set in Tidhold:Thumbnails:Timeout. Its process was stopped.")]
    private static partial void LogTimedOut(ILogger logger, string path, TimeSpan timeout);

    [LoggerMessage(Level = LogLevel.Information, Message = "No thumbnail for {Path}: {Reason}")]
    private static partial void LogUnreadable(ILogger logger, string path, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The thumbnail process of {Path} failed with exit code {ExitCode}: {Reason}")]
    private static partial void LogFailed(ILogger logger, string path, int exitCode, string reason);
}
