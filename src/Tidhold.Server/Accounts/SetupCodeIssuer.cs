using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tidhold.Server.Data;

namespace Tidhold.Server.Accounts;

/// <summary>At start, creates the setup code while no account exists, or removes a code left from before the first account.</summary>
internal sealed partial class SetupCodeIssuer(
    IServiceScopeFactory scopeFactory,
    SetupCode setupCode,
    SetupCodeFile file,
    ILogger<SetupCodeIssuer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
            if (await users.Users.AnyAsync(cancellationToken).ConfigureAwait(false))
            {
                file.Delete();
                return;
            }
        }

        var code = setupCode.Generate();
        await file.WriteAsync(code, cancellationToken).ConfigureAwait(false);
        LogSetupCode(logger, code, file.Path);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Warning, Message = "No account exists yet. Open Tidhold and create the administrator with the setup code {Code}, also written to {File}.")]
    private static partial void LogSetupCode(ILogger logger, string code, string file);
}
