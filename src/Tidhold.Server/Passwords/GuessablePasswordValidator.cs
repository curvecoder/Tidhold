using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;

namespace Tidhold.Server.Passwords;

/// <summary>
/// Refuses an account password an attacker would try first: one in the shipped list of leaked passwords, or the account's
/// own user name or display name (ADR 0043). Identity runs it on every password chosen: setup, invitation, reset link,
/// administrator recovery and change. A hash replaced at sign-in is not checked again, the password itself did not change.
/// </summary>
internal sealed class GuessablePasswordValidator(LeakedPasswordList leaked, IOptions<PasswordStorageOptions> options) : IPasswordValidator<TidholdUser>
{
    /// <summary>Error code of a password found in the list.</summary>
    public const string LeakedCode = "PasswordLeaked";

    /// <summary>Error code of a password equal to the account's user name or display name.</summary>
    public const string AccountNameCode = "PasswordIsAccountName";

    public Task<IdentityResult> ValidateAsync(UserManager<TidholdUser> manager, TidholdUser user, string? password)
    {
        if (password is null)
        {
            return Task.FromResult(IdentityResult.Success);
        }

        if (string.Equals(password, user.UserName, StringComparison.OrdinalIgnoreCase) || string.Equals(password, user.DisplayName, StringComparison.OrdinalIgnoreCase))
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError
            {
                Code = AccountNameCode,
                Description = "The password cannot be the user name or the display name.",
            }));
        }

        if (options.Value.RefuseLeakedPasswords && leaked.Contains(password))
        {
            return Task.FromResult(IdentityResult.Failed(new IdentityError { Code = LeakedCode, Description = "This password is in a list of leaked passwords. Choose another one." }));
        }

        return Task.FromResult(IdentityResult.Success);
    }
}
