using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Tidhold.Ctl;

/// <summary>
/// Leaves a report beside the database when an update is rolled back, so that the server sends an alert at its next start
/// (ADR 0023): nobody watches the terminal of an unattended update.
/// </summary>
internal sealed class UpdateFailureRecorder(IOptions<ReleasesOptions> options, TimeProvider clock, TextWriter output)
{
    /// <summary>File name the server looks for in its data folder.</summary>
    public const string FileName = "update-failure.json";

    public async Task RecordAsync(ReleaseVersion failed, ReleaseVersion running, CancellationToken cancellationToken)
    {
        var folder = Path.GetDirectoryName(options.Value.DatabaseFile);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            return;
        }

        var report = new { failedVersion = failed.ToString(), runningVersion = running.ToString(), at = clock.GetUtcNow() };
        // tidholdctl runs as root in a folder the service can write: the report is written to a new file and renamed over
        // the path, so a link planted there is replaced instead of followed to a file of root's.
        var temporary = Path.Combine(folder, $".{FileName}.{Guid.NewGuid():N}");
        try
        {
            var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await using (stream.ConfigureAwait(false))
            {
                await JsonSerializer.SerializeAsync(stream, report, cancellationToken: cancellationToken).ConfigureAwait(false);
            }

            File.Move(temporary, Path.Combine(folder, FileName), overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            File.Delete(temporary);
            // The rollback itself succeeded or failed already. Only the alert is lost, so say it and go on.
            await output.WriteLineAsync($"The server will not be told about this failed update: {exception.Message}").ConfigureAwait(false);
        }
    }
}
