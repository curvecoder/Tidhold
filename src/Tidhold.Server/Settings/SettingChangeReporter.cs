using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Security;

namespace Tidhold.Server.Settings;

/// <summary>
/// Records every change made from the settings screen in the security log, with who made it and the values before and
/// after, and tells every other administrator of a sensitive change through their activity feed (ADR 0037).
/// </summary>
internal sealed class SettingChangeReporter(
    ISecurityEventLog securityLog,
    ActivityRecorder activity,
    UserManager<TidholdUser> users,
    IHostApplicationLifetime lifetime)
{
    // A secret is never written to a log: the line says that it changed, not what it holds.
    private const string HiddenSecret = "(secret)";

    public async Task ReportAsync(HttpContext context, SettingDescriptor setting, string? before, string? after)
    {
        securityLog.Record(new SecurityEvent(
            SecurityEventKind.SettingChanged,
            context.Connection.RemoteIpAddress,
            context.Request.Path.Value ?? "/",
            [
                new("by", context.User.Identity?.Name ?? string.Empty),
                new("key", setting.Key),
                new("old", Shown(setting, before)),
                new("new", Shown(setting, after)),
            ]));

        if (!setting.IsSensitive || !Guid.TryParse(users.GetUserId(context.User), out var actorId))
        {
            return;
        }

        // The value is already stored when this runs. Following the client's token would let whoever made the change drop
        // the connection and keep the other administrators from hearing of it, so only the server shutting down stops it.
        await activity.RecordSettingChangedAsync(actorId, setting.Key, lifetime.ApplicationStopping).ConfigureAwait(false);
    }

    private static string Shown(SettingDescriptor setting, string? value) => setting.IsSecret ? HiddenSecret : value ?? string.Empty;
}
