namespace Tidhold.Server.Network;

/// <summary>
/// Warns the administrator once when a proxy that is not declared sends X-Forwarded-For: every client then shares
/// the address of that proxy, one abuser exhausts the limit for everybody and fail2ban would ban the proxy.
/// </summary>
internal sealed partial class UntrustedForwardingDetector(ILogger<UntrustedForwardingDetector> logger)
{
    private const string OriginalForHeader = "X-Original-For";
    private int _warned;

    public void Inspect(HttpContext context)
    {
        var headers = context.Request.Headers;

        // The forwarded headers step keeps X-Forwarded-For untouched and adds no X-Original-For when it does not trust the sender.
        if (!headers.ContainsKey("X-Forwarded-For") || headers.ContainsKey(OriginalForHeader))
        {
            return;
        }

        if (Interlocked.Exchange(ref _warned, 1) == 0)
        {
            LogUntrustedForwarding(logger, ClientAddressFormatter.Format(context.Connection.RemoteIpAddress), ReverseProxyOptions.SectionName);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Address} sends X-Forwarded-For but is not a trusted proxy: add it to {Section}:KnownProxies or {Section}:KnownNetworks, otherwise every client is seen as this address")]
    private static partial void LogUntrustedForwarding(ILogger logger, string address, string section);
}
