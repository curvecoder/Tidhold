namespace Tidhold.Server.Api;

/// <summary>A token that lets a script or Home Assistant call <c>/api/v1</c> for one account, with limited rights (ADR 0041).</summary>
internal sealed class ApiToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Name given at creation, such as the program it goes into.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Public part of the token, by which it is found without comparing secrets.</summary>
    public string PublicId { get; set; } = string.Empty;

    /// <summary>SHA-256 of the whole token. The token itself is shown once and never stored.</summary>
    public byte[] SecretHash { get; set; } = [];

    public ApiScopes Scopes { get; set; }

    /// <summary>Networks in CIDR form the token is accepted from, one per line. Empty accepts any network the server allows.</summary>
    public string Networks { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Last request it opened, written at most once per <c>LastUsedUpdateInterval</c>.</summary>
    public DateTimeOffset? LastUsedAt { get; set; }
}
