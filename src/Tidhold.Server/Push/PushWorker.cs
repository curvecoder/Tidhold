using System.Data.Common;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Push;

/// <summary>Sends the notices of <see cref="PushQueue"/>, a few at a time, each in its own scope (ADR 0055).</summary>
internal sealed partial class PushWorker(PushQueue queue, IServiceScopeFactory scopes, IOptions<PushOptions> options, ILogger<PushWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = options.Value.Parallelism, CancellationToken = stoppingToken };
        return Parallel.ForEachAsync(queue.Reader.ReadAllAsync(stoppingToken), parallel, DeliverAsync);
    }

    private async ValueTask DeliverAsync(PushNotice notice, CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            try
            {
                await scope.ServiceProvider.GetRequiredService<PushDelivery>().DeliverAsync(notice, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is DbException or DbUpdateException or CryptographicException)
            {
                // A busy database or a Data Protection key that cannot open the server's key loses this notice only. The worker
                // goes on with the next one.
                LogNotSent(exception, notice.UserId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A notification for account {UserId} could not be sent.")]
    private partial void LogNotSent(Exception exception, Guid userId);
}
