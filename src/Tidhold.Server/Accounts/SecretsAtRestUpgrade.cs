using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Encrypts at start the second-factor secrets an earlier version wrote in clear (ADR 0022). It runs after the database
/// migrations, which are registered before it.
/// </summary>
internal sealed partial class SecretsAtRestUpgrade(IServiceScopeFactory scopeFactory, ILogger<SecretsAtRestUpgrade> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var secrets = scope.ServiceProvider.GetRequiredService<SecondFactorSecretProtector>();
            var names = SecondFactorSecretProtector.Names;
            var tokens = await database.UserTokens
                .Where(token => token.LoginProvider == SecondFactorSecretProtector.IdentityProvider && names.Contains(token.Name) && token.Value != null)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var inClear = tokens.Where(token => token.Value is { } value && !SecondFactorSecretProtector.IsProtected(value)).ToList();
            if (inClear.Count == 0)
            {
                return;
            }

            inClear.ForEach(token => token.Value = secrets.Protect(token.Value ?? string.Empty));
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            LogEncrypted(inClear.Count);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Encrypted {Count} second-factor secrets that an earlier version kept in clear.")]
    private partial void LogEncrypted(int count);
}
