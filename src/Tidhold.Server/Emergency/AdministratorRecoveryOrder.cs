using System.Buffers.Text;
using System.Globalization;

namespace Tidhold.Server.Emergency;

/// <summary>
/// What <c>tidholdctl recover-admin</c> asks, as it writes it: one <c>name=value</c> line per field (ADR 0040).
/// </summary>
/// <param name="UserName">The account to take back.</param>
/// <param name="MakeAdministrator">Whether to make the account an administrator if it is not one.</param>
/// <param name="ExpiresAt">When the link stops working.</param>
/// <param name="TokenHash">SHA-256 of the token tidholdctl printed. The server never sees the token itself.</param>
internal sealed record AdministratorRecoveryOrder(string UserName, bool MakeAdministrator, DateTimeOffset ExpiresAt, byte[] TokenHash)
{
    private const int HashBytes = 32;

    /// <summary>The order the lines hold, or the reason they hold none.</summary>
    public static (AdministratorRecoveryOrder? Order, string? Error) Parse(IEnumerable<string> lines)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines.Where(line => line.Length > 0))
        {
            var separator = line.IndexOf('=', StringComparison.Ordinal);
            if (separator <= 0 || !fields.TryAdd(line[..separator], line[(separator + 1)..]))
            {
                return (null, "each line must be a field given once, such as user-name=ana.");
            }
        }

        if (!fields.TryGetValue("user-name", out var userName) || string.IsNullOrWhiteSpace(userName))
        {
            return (null, "the user name is missing.");
        }

        if (!fields.TryGetValue("make-administrator", out var make) || make is not ("true" or "false"))
        {
            return (null, "make-administrator must be true or false.");
        }

        if (!fields.TryGetValue("expires-at", out var expiry)
            || !DateTimeOffset.TryParse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt))
        {
            return (null, "expires-at must be a date and time.");
        }

        if (!fields.TryGetValue("token-hash", out var hash) || !Base64Url.IsValid(hash) || Base64Url.DecodeFromChars(hash) is not { Length: HashBytes } tokenHash)
        {
            return (null, "token-hash must be the SHA-256 of the token, in base64url.");
        }

        return (new AdministratorRecoveryOrder(userName, string.Equals(make, "true", StringComparison.Ordinal), expiresAt.ToUniversalTime(), tokenHash), null);
    }
}
