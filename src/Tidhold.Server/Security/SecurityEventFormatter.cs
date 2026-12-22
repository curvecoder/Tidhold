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

        var line = new StringBuilder(string.Create(
            CultureInfo.InvariantCulture,
            $"{timestamp.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss.fff'Z'} event={FormatKind(securityEvent.Kind)} client={ClientAddressFormatter.Format(securityEvent.ClientAddress)} path=\"{EncodePath(securityEvent.Path, maximumPathLength)}\""));

        // Values are encoded like the path, so a setting value cannot close its quotes or start a forged line.
        foreach (var (name, value) in securityEvent.Fields ?? [])
        {
            line.Append(' ').Append(name).Append("=\"").Append(EncodePath(value, maximumPathLength)).Append('"');
        }

        return line.ToString();
    }

    public static string FormatKind(SecurityEventKind kind) => kind switch
    {
        SecurityEventKind.RateLimitExceeded => "rate-limit-exceeded",
        SecurityEventKind.SignInFailed => "sign-in-failed",
        SecurityEventKind.SignInBlocked => "sign-in-blocked",
        SecurityEventKind.SetupCodeRejected => "setup-code-rejected",
        SecurityEventKind.SecondFactorFailed => "second-factor-failed",
        SecurityEventKind.PasskeyFailed => "passkey-failed",
        SecurityEventKind.LinkTokenRejected => "link-token-rejected",
        SecurityEventKind.PublicLinkNotFound => "public-link-not-found",
        SecurityEventKind.PublicLinkPasswordFailed => "public-link-password-failed",
        SecurityEventKind.AddressBlocked => "address-blocked",
        SecurityEventKind.AppPasswordFailed => "app-password-failed",
        SecurityEventKind.ApiTokenRejected => "api-token-rejected",
        SecurityEventKind.SettingChanged => "setting-changed",
        SecurityEventKind.AllowedNetworksChanged => "allowed-networks-changed",
        SecurityEventKind.AddressBanned => "address-banned",
        SecurityEventKind.AutomaticBanLimitReached => "automatic-ban-limit-reached",
        SecurityEventKind.LockdownStarted => "lockdown-started",
        SecurityEventKind.LockdownLifted => "lockdown-lifted",
        SecurityEventKind.AdministratorRecoveryRequested => "admin-recovery-requested",
        SecurityEventKind.AdministratorRecoveryUsed => "admin-recovery-used",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Every security event kind needs a name in the log format."),
    };

    private static string EncodePath(string path, int maximumLength)
    {
        var builder = new StringBuilder(Math.Min(path.Length, maximumLength));
        Span<byte> bytes = stackalloc byte[4];
        foreach (var rune in path.EnumerateRunes())
        {
            if (rune.IsAscii && IsKeptAsIs((char)rune.Value))
            {
                if (builder.Length + 1 > maximumLength)
                {
                    break;
                }

                builder.Append((char)rune.Value);
                continue;
            }

            var length = rune.EncodeToUtf8(bytes);
            if (builder.Length + (length * 3) > maximumLength)
            {
                break;
            }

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
