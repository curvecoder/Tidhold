namespace Tidhold.Server.Security;

/// <summary>
/// Headers added to every response, keyed by header name under <c>Tidhold:SecurityHeaders</c>.
/// A configured value replaces the default, an empty value removes the header, a new name adds one.
/// </summary>
internal sealed class SecurityHeadersOptions
{
    public const string SectionName = "Tidhold:SecurityHeaders";

    public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        // The interface ships all its assets, so no other origin is ever needed (ADR 0005).
        ["Content-Security-Policy"] = "default-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'; object-src 'none'",
        ["X-Content-Type-Options"] = "nosniff",
        ["X-Frame-Options"] = "DENY",
        ["Referrer-Policy"] = "no-referrer",
        ["Cross-Origin-Opener-Policy"] = "same-origin",
    };
}
