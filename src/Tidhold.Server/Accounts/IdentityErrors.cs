using Microsoft.AspNetCore.Identity;

namespace Tidhold.Server.Accounts;

/// <summary>Turns Identity errors into the field errors of a validation problem, keyed by Identity's error code.</summary>
internal static class IdentityErrors
{
    public static Dictionary<string, string[]> ToDictionary(IdentityResult result) =>
        result.Errors.GroupBy(error => error.Code, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Description).ToArray(), StringComparer.Ordinal);
}
