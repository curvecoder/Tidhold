using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Emergency;

/// <summary>Records that a recovery link was used, in the security log and for the other administrators (ADR 0040).</summary>
internal sealed class AdministratorRecoveryNotice(ISecurityEventLog securityLog, ActivityRecorder activity, IHostApplicationLifetime lifetime)
{
    public Task RecordUsedAsync(HttpContext context, TidholdUser user)
    {
        var userName = user.UserName ?? string.Empty;
        securityLog.Record(new SecurityEvent(
            SecurityEventKind.AdministratorRecoveryUsed, context.Connection.RemoteIpAddress, context.Request.Path.Value ?? "/", [new("user", userName)]));

        // The password is already set when this runs: only the server shutting down stops the others from hearing of it.
        return activity.RecordAdministratorRecoveredAsync(user.Id, userName, lifetime.ApplicationStopping);
    }
}
