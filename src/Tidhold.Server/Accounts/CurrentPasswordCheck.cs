using Microsoft.AspNetCore.Identity;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Answers a sensitive change of the account when its current password was refused: a wrong password is a field error
/// the interface shows, a locked address is a 429.
/// </summary>
internal static class CurrentPasswordCheck
{
    public static IResult? Refusal(SignInOutcome outcome)
    {
        switch (outcome.Kind)
        {
            case SignInOutcomeKind.SignedIn:
                return null;
            case SignInOutcomeKind.AddressLocked:
                return TypedResults.Problem(statusCode: StatusCodes.Status429TooManyRequests, detail: "Too many failed attempts from this address.");
            default:
                var mismatch = new IdentityErrorDescriber().PasswordMismatch();
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { [mismatch.Code] = [mismatch.Description] });
        }
    }
}
