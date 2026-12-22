using Microsoft.Extensions.Options;
using Tidhold.Server.Activity;
using Tidhold.Server.Hosting;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Emergency;

/// <summary>
/// Starts or lifts the lockdown that <c>tidholdctl lockdown</c> asked for in the request file, at start, then deletes the file
/// (ADR 0040). The file holds <c>start</c> or <c>lift</c>.
/// </summary>
internal sealed partial class LockdownRequest(
    IServiceScopeFactory scopes,
    IOptions<EmergencyOptions> options,
    IOptions<StorageOptions> storage,
    IRequestFileAuthorCheck authors,
    ILogger<LockdownRequest> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken) => ApplyAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Applies the request file, if there is one.</summary>
    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        var request = new StartRequestFile(Path.Combine(storage.Value.DataDirectory, options.Value.LockdownRequestFile), authors, logger);
        if (await request.ReadAsync(cancellationToken).ConfigureAwait(false) is not { } lines)
        {
            return;
        }

        var asked = string.Join(' ', lines.Select(line => line.Trim()).Where(line => line.Length > 0));
        if (asked is not ("start" or "lift"))
        {
            request.Refuse("it must hold start or lift.");
            return;
        }

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var lockdown = scope.ServiceProvider.GetRequiredService<LockdownState>();
            if (string.Equals(asked, "start", StringComparison.Ordinal))
            {
                await lockdown.StartAsync(cancellationToken).ConfigureAwait(false);
                LogStarted();
            }
            else
            {
                await lockdown.LiftAsync(new LockdownAuthor(ActivityRecorder.ControlToolName, ActorId: null, ClientAddress: null, ActivityRecorder.ControlToolName), cancellationToken)
                    .ConfigureAwait(false);
                LogLifted();
            }
        }

        request.Delete();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "tidholdctl put the server in lockdown. Every account was signed out, and only administrators can sign in.")]
    private partial void LogStarted();

    [LoggerMessage(Level = LogLevel.Warning, Message = "tidholdctl lifted the lockdown.")]
    private partial void LogLifted();
}
