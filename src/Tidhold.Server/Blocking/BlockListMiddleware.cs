using Tidhold.Server.Security;

namespace Tidhold.Server.Blocking;

/// <summary>Answers 403 to a blocked client before any other processing, and records the event for fail2ban.</summary>
internal sealed class BlockListMiddleware(RequestDelegate next, BlockList blockList, ISecurityEventLog securityLog)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var address = context.Connection.RemoteIpAddress;
        if (!await blockList.IsBlockedAsync(address, context.RequestAborted).ConfigureAwait(false))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        securityLog.Record(new SecurityEvent(SecurityEventKind.AddressBlocked, address, context.Request.Path.Value ?? "/"));
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
    }
}
