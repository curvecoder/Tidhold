using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Chat;

/// <summary>
/// Checks the session of an open event stream again while it runs, as the cookie check does for each request: the stream
/// is one long response, which that check never sees again.
/// </summary>
internal sealed class ChatSessionCheck(IServiceScopeFactory scopes, IOptions<AccountOptions> accounts, SessionRevocations revocations, TimeProvider time)
{
    public Session For(ClaimsPrincipal principal) => new(this, principal);

    private DateTimeOffset Now() => time.GetUtcNow();

    private TimeSpan Interval() => accounts.Value.SessionValidationInterval;

    private bool AreSessionsEndedSince(DateTimeOffset at) => revocations.AnySince(at);

    private async Task<bool> CheckAsync(ClaimsPrincipal principal)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<TidholdUser>>();
            var user = await signIn.ValidateSecurityStampAsync(principal).ConfigureAwait(false);
            return user is { IsDisabled: false };
        }
    }

    /// <summary>The session of one stream, checked once per <c>SessionValidationInterval</c>, and at once when sessions were ended.</summary>
    internal sealed class Session(ChatSessionCheck owner, ClaimsPrincipal principal)
    {
        private DateTimeOffset _checkedAt = owner.Now();

        public async Task<bool> IsValidAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var now = owner.Now();
            if (now - _checkedAt < owner.Interval() && !owner.AreSessionsEndedSince(_checkedAt))
            {
                return true;
            }

            _checkedAt = now;
            return await owner.CheckAsync(principal).ConfigureAwait(false);
        }
    }
}
