using Microsoft.Extensions.Options;
using Tidhold.Server.Security;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Rejects over-long fields before any database query or password hash, so a hostile request cannot make the server spend
/// memory or time on them. The messages name the field and its limit, never its content.
/// </summary>
internal sealed class AccountInputLimits(IOptions<AccountOptions> options, IOptions<PasskeyOptions> passkeys)
{
    // Codes are six digits or a recovery code of a dozen characters. Anything longer is not a code. A format, not a choice.
    private const int CodeMaximumLength = 64;

    public Dictionary<string, string[]>? Check(SignInRequest request) =>
        Errors(UserName(request.UserName), Password("password", request.Password));

    public Dictionary<string, string[]>? Check(SetupRequest request) =>
        Errors(
            UserName(request.UserName),
            Field("displayName", request.DisplayName, options.Value.DisplayNameMaximumLength),
            Password("password", request.Password));

    public Dictionary<string, string[]>? Check(ChangePasswordRequest request) =>
        Errors(Password("currentPassword", request.CurrentPassword), Password("newPassword", request.NewPassword));

    public static Dictionary<string, string[]>? Check(SecondFactorSignInRequest request) => Errors(Field("code", request.Code, CodeMaximumLength));

    // Identity throws on an empty assertion rather than refusing it, which would answer a server error.
    public static Dictionary<string, string[]>? Check(PasskeySignInRequest request) =>
        string.IsNullOrWhiteSpace(request.Credential)
            ? new Dictionary<string, string[]>(StringComparer.Ordinal) { ["credential"] = ["Sign in with the passkey your browser offers."] }
            : null;

    public static Dictionary<string, string[]>? Check(RecoveryCodeSignInRequest request) => Errors(Field("code", request.Code, CodeMaximumLength));

    public Dictionary<string, string[]>? Check(CurrentPasswordRequest request) => Errors(Password("currentPassword", request.CurrentPassword));

    public Dictionary<string, string[]>? Check(EnableAuthenticatorRequest request) =>
        Errors(Password("currentPassword", request.CurrentPassword), Field("code", request.Code, CodeMaximumLength));

    public Dictionary<string, string[]>? Check(PasskeyRegistrationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return new Dictionary<string, string[]>(StringComparer.Ordinal) { ["name"] = ["Give the passkey a name, such as the device it is on."] };
        }

        // Identity throws on an empty credential rather than refusing it, as for an assertion.
        if (string.IsNullOrWhiteSpace(request.Credential))
        {
            return new Dictionary<string, string[]>(StringComparer.Ordinal) { ["credential"] = ["The passkey could not be verified. Start again from this page."] };
        }

        return Errors(Field("name", request.Name, passkeys.Value.NameMaximumLength), Password("currentPassword", request.CurrentPassword));
    }

    public Dictionary<string, string[]>? Check(ReauthenticationRequest request) =>
        Errors(Password("password", request.Password), Field("code", request.Code ?? string.Empty, CodeMaximumLength), Field("recoveryCode", request.RecoveryCode ?? string.Empty, CodeMaximumLength));

    public static Dictionary<string, string[]>? Check(AccountLinkRequest request) => Errors(Field("token", request.Token, RandomToken.MaximumLength));

    public Dictionary<string, string[]>? Check(AccountLinkPasswordRequest request) =>
        Errors(Field("token", request.Token, RandomToken.MaximumLength), Password("newPassword", request.NewPassword));

    public Dictionary<string, string[]>? Check(string userName, string displayName) =>
        Errors(UserName(userName), Field("displayName", displayName, options.Value.DisplayNameMaximumLength));

    private (string Field, int Limit)? UserName(string value) => Field("userName", value, options.Value.UserNameMaximumLength);

    private (string Field, int Limit)? Password(string field, string value) => Field(field, value, options.Value.PasswordMaximumLength);

    private static (string Field, int Limit)? Field(string field, string value, int limit) => value.Length > limit ? (field, limit) : null;

    private static Dictionary<string, string[]>? Errors(params (string Field, int Limit)?[] checks)
    {
        var errors = checks.OfType<(string Field, int Limit)>()
            .ToDictionary(error => error.Field, error => new[] { $"At most {error.Limit} characters." }, StringComparer.Ordinal);
        return errors.Count == 0 ? null : errors;
    }
}
