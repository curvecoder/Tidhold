using System.Net;
using System.Text;

namespace Tidhold.Server.Push;

/// <summary>
/// Decides whether a subscription address may be posted to: <c>https</c> on the default port, without a user name, on a
/// host of the administrator's list. A list entry <c>*.example.com</c> takes the hosts below example.com, not example.com
/// itself. The address comes from a browser the user controls, so this is what keeps the server from posting anywhere else.
/// </summary>
internal sealed class PushEndpointPolicy(IReadOnlyList<string> allowedHosts, int maximumLength)
{
    public bool Accepts(string endpoint)
    {
        // Push services give plain ASCII addresses. Refusing anything else keeps international host names, whose conversion
        // throws on some characters (found by AFL++, fuzz/findings/push-device), out of the comparison.
        if (string.IsNullOrEmpty(endpoint) || endpoint.Length > maximumLength || !Ascii.IsValid(endpoint)
            || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
        {
            return false;
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || !uri.IsDefaultPort || uri.UserInfo.Length > 0
            || IPAddress.TryParse(uri.Host, out _))
        {
            return false;
        }

        var host = uri.Host;
        return allowedHosts.Any(allowed => Matches(host, allowed));
    }

    private static bool Matches(string host, string allowed)
    {
        if (!allowed.StartsWith("*.", StringComparison.Ordinal))
        {
            return string.Equals(host, allowed, StringComparison.OrdinalIgnoreCase);
        }

        var suffix = allowed[1..];
        return host.Length > suffix.Length && host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
    }
}
