using System.Globalization;
using System.Security.Claims;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Claims the session cookie carries beyond the account: the mark of a session opened with two factors, as Identity writes
/// it after a second-factor sign-in, and the time the administrator last typed their password and second factor again.
/// </summary>
internal static class AccountClaims
{
    public const string AuthenticationMethod = "amr";
    public const string MultipleFactors = "mfa";

    /// <summary>Time of the last re-authentication, in Unix milliseconds (ADR 0037).</summary>
    public const string ReauthenticatedAt = "tidhold:reauthenticated-at";

    public static Claim SecondFactorUsed() => new(AuthenticationMethod, MultipleFactors);

    public static bool HasSecondFactor(ClaimsPrincipal principal) => principal.HasClaim(AuthenticationMethod, MultipleFactors);

    public static Claim Reauthenticated(DateTimeOffset at) =>
        new(ReauthenticatedAt, at.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64);

    /// <summary>True when the session holds a re-authentication made at <paramref name="since"/> or later.</summary>
    public static bool ReauthenticatedSince(ClaimsPrincipal principal, DateTimeOffset since) =>
        principal.FindFirst(ReauthenticatedAt) is { } claim
        && long.TryParse(claim.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds)
        && DateTimeOffset.FromUnixTimeMilliseconds(milliseconds) >= since;

    /// <summary>Keeps the two-factor mark and the re-authentication time when Identity rebuilds a session from the account.</summary>
    public static void CarryOver(ClaimsPrincipal? current, ClaimsPrincipal? rebuilt)
    {
        if (current is null || rebuilt?.Identity is not ClaimsIdentity identity)
        {
            return;
        }

        if (HasSecondFactor(current) && !HasSecondFactor(rebuilt))
        {
            identity.AddClaim(SecondFactorUsed());
        }

        if (current.FindFirst(ReauthenticatedAt) is { } reauthenticated && rebuilt.FindFirst(ReauthenticatedAt) is null)
        {
            identity.AddClaim(new Claim(ReauthenticatedAt, reauthenticated.Value, reauthenticated.ValueType));
        }
    }
}
