using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;

namespace Tidhold.Server.Settings;

/// <summary>
/// A sensitive change goes through only within the lifetime of a re-authentication made in this very session (ADR 0037):
/// sensitive settings, the allowed networks lists (ADR 0039), and what gives someone an administrator's rights or a way in.
/// </summary>
internal sealed class SensitiveChangeCheck(IOptions<SettingsOptions> options, TimeProvider clock)
{
    /// <summary>Problem type of a sensitive change asked without a recent re-authentication, which the interface answers with its dialog.</summary>
    public const string ReauthenticationRequired = "reauthentication-required";

    /// <summary>The answer refusing the change, or null when the session was re-authenticated recently enough.</summary>
    public IResult? Refusal(HttpContext context) =>
        AccountClaims.ReauthenticatedSince(context.User, clock.GetUtcNow() - options.Value.ReauthenticationLifetime)
            ? null
            : TypedResults.Problem("Type your password and second factor again to change this setting.", statusCode: StatusCodes.Status403Forbidden, type: ReauthenticationRequired);
}
