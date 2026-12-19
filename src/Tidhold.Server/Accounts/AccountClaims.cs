using System.Security.Claims;

namespace Tidhold.Server.Accounts;

/// <summary>The claim that tells a session opened with two factors, as Identity writes it after a second-factor sign-in.</summary>
internal static class AccountClaims
{
    public const string AuthenticationMethod = "amr";
    public const string MultipleFactors = "mfa";

    public static Claim SecondFactorUsed() => new(AuthenticationMethod, MultipleFactors);

    public static bool HasSecondFactor(ClaimsPrincipal principal) => principal.HasClaim(AuthenticationMethod, MultipleFactors);

    /// <summary>Keeps the two-factor mark when Identity rebuilds a session from the account.</summary>
    public static void CarryOver(ClaimsPrincipal? current, ClaimsPrincipal? rebuilt)
    {
        if (current is null || !HasSecondFactor(current) || rebuilt is null || HasSecondFactor(rebuilt))
        {
            return;
        }

        if (rebuilt.Identity is ClaimsIdentity identity)
        {
            identity.AddClaim(SecondFactorUsed());
        }
    }
}
