namespace Tidhold.Server.Api;

/// <summary>A personal token to create from the account screen.</summary>
/// <param name="Name">What the user calls it, such as the program it goes into.</param>
/// <param name="Scopes">Names of the rights, such as <c>files:read</c>.</param>
/// <param name="ExpiresInDays">Days before it stops working, at most <c>MaximumLifetimeDays</c>.</param>
/// <param name="Networks">Networks in CIDR form it is accepted from. Empty or missing accepts any network the server allows.</param>
/// <param name="CurrentPassword">The account password, checked like a sign-in.</param>
internal sealed record CreateApiTokenRequest(string Name, IReadOnlyList<string> Scopes, int ExpiresInDays, IReadOnlyList<string>? Networks, string CurrentPassword);

/// <summary>A token an administrator creates for a service account, which has no password to type.</summary>
internal sealed record CreateServiceTokenRequest(string Name, IReadOnlyList<string> Scopes, int ExpiresInDays, IReadOnlyList<string>? Networks);

/// <summary>A token as listed: never the token itself.</summary>
internal sealed record ApiTokenView(
    Guid Id, string Name, IReadOnlyList<string> Scopes, IReadOnlyList<string> Networks, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt, DateTimeOffset? LastUsedAt);

/// <summary>A new token, with the token in clear for this one answer.</summary>
internal sealed record CreatedApiToken(
    Guid Id, string Name, string Token, IReadOnlyList<string> Scopes, IReadOnlyList<string> Networks, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);

/// <summary>The tokens of an account that an administrator revoked at once.</summary>
internal sealed record RevokedApiTokens(int Revoked);

/// <summary>A token request once checked: what is stored.</summary>
internal sealed record ApiTokenSpecification(string Name, ApiScopes Scopes, IReadOnlyList<string> Networks, int ExpiresInDays);
