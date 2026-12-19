using Microsoft.Extensions.Options;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Rejects over-long fields before any database query or password hash, so a hostile request cannot make the server spend
/// memory or time on them. The messages name the field and its limit, never its content.
/// </summary>
internal sealed class AccountInputLimits(IOptions<AccountOptions> options)
{
    public Dictionary<string, string[]>? Check(SignInRequest request) =>
        Errors(UserName(request.UserName), Password("password", request.Password));

    public Dictionary<string, string[]>? Check(SetupRequest request) =>
        Errors(
            UserName(request.UserName),
            Field("displayName", request.DisplayName, options.Value.DisplayNameMaximumLength),
            Password("password", request.Password));

    public Dictionary<string, string[]>? Check(ChangePasswordRequest request) =>
        Errors(Password("currentPassword", request.CurrentPassword), Password("newPassword", request.NewPassword));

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
