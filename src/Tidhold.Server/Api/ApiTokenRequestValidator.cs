using Microsoft.Extensions.Options;
using Tidhold.Server.Blocking;

namespace Tidhold.Server.Api;

/// <summary>Checks the name, rights, lifetime and networks of a token to create, the same way for users and service accounts.</summary>
internal sealed class ApiTokenRequestValidator(IOptions<ApiTokenOptions> options)
{
    /// <summary>The token to store, or the answer that refuses it.</summary>
    /// <param name="allowed">The scopes this account may give its tokens.</param>
    public (ApiTokenSpecification? Specification, IResult? Refusal) Check(
        string name, IReadOnlyList<string> scopeNames, int expiresInDays, IReadOnlyList<string>? networkNames, ApiScopes allowed)
    {
        var limits = options.Value;
        var trimmed = name.Trim();
        if (trimmed.Length == 0 || trimmed.Length > limits.NameMaximumLength)
        {
            return Invalid(new(StringComparer.Ordinal) { ["name"] = [$"Give a name of 1 to {limits.NameMaximumLength} characters."] });
        }

        if (ApiScopeNames.Parse(scopeNames) is not { } scopes || scopes == ApiScopes.None)
        {
            return Invalid(new(StringComparer.Ordinal) { ["scopes"] = ["Choose at least one right among files:read, files:write, shares:read, chat:read, chat:write and status:read."] });
        }

        if ((scopes & ~allowed) != ApiScopes.None)
        {
            return Invalid(new(StringComparer.Ordinal) { ["scopes"] = ["This account cannot give these rights to a token."] });
        }

        // A monitoring token tells the health of the server only: stolen from a Home Assistant box, it opens nothing else.
        if (scopes.HasFlag(ApiScopes.StatusRead) && scopes != ApiScopes.StatusRead)
        {
            return Invalid(new(StringComparer.Ordinal) { ["scopes"] = ["A monitoring token carries status:read alone."] });
        }

        if (expiresInDays < 1 || expiresInDays > limits.MaximumLifetimeDays)
        {
            return Invalid(new(StringComparer.Ordinal) { ["expiresInDays"] = [$"A token lasts from 1 to {limits.MaximumLifetimeDays} days."] });
        }

        var networks = (networkNames ?? []).Select(entry => entry.Trim()).Where(entry => entry.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (networks.Count > limits.MaximumNetworks)
        {
            return Invalid(new(StringComparer.Ordinal) { ["networks"] = [$"A token is limited to at most {limits.MaximumNetworks} networks."] });
        }

        var parsed = networks.Select(BlockedRange.Parse).ToList();
        if (parsed.Any(network => network is null))
        {
            return Invalid(new(StringComparer.Ordinal) { ["networks"] = ["Write each network in CIDR form, such as 192.168.1.0/24."] });
        }

        return (new ApiTokenSpecification(trimmed, scopes, [.. parsed.OfType<System.Net.IPNetwork>().Select(network => network.ToString())], expiresInDays), null);
    }

    // The field and its text are written together at each call, so that the check of server texts finds every text.
    private static (ApiTokenSpecification?, IResult?) Invalid(Dictionary<string, string[]> errors) => (null, TypedResults.ValidationProblem(errors));
}
