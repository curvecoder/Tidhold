using System.Globalization;
using System.Text;
using Tidhold.Server.Network;

namespace Tidhold.Server.Security;

/// <summary>
/// Writes security events in the stable one-line format read by fail2ban and CrowdSec (ADR 0005).
/// Fields never contain a space, quote or line break, so a client cannot forge a field or a line through the path.
/// </summary>
internal static class SecurityEventFormatter
{
    public static string Format(SecurityEvent securityEvent, DateTimeOffset timestamp, int maximumPathLength)
    {
        ArgumentNullException.ThrowIfNull(securityEvent);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{timestamp.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff'Z'} event={FormatKind(securityEvent.Kind)} client={ClientAddressFormatter.Format(securityEvent.ClientAddress)} path=\"{EncodePath(securityEvent.Path, maximumPathLength)}\"");
    }

    public static string FormatKind(SecurityEventKind kind) => kind switch
    {
        SecurityEventKind.RateLimitExceeded => "rate-limit-exceeded",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Every security event kind needs a name in the log format."),
    };

    private static string EncodePath(string path, int maximumPathLength)
    {
        var source = path.Length > maximumPathLength ? path[..maximumPathLength] : path;
        var builder = new StringBuilder(source.Length);
        Span<byte> bytes = stackalloc byte[4];
        foreach (var rune in source.EnumerateRunes())
        {
            if (rune.IsAscii && IsKeptAsIs((char)rune.Value))
            {
                builder.Append((char)rune.Value);
                continue;
            }

            var length = rune.EncodeToUtf8(bytes);
            foreach (var value in bytes[..length])
            {
                builder.Append('%').Append(value.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    // The unreserved and path characters of RFC 3986, minus '%' so an encoded sequence stays unambiguous.
    private static bool IsKeptAsIs(char character) =>
        char.IsAsciiLetterOrDigit(character) || "-._~/!$&'()*+,;=:@".Contains(character, StringComparison.Ordinal);
}
