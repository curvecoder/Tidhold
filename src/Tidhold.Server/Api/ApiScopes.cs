namespace Tidhold.Server.Api;

/// <summary>
/// The rights an API token may carry (ADR 0041). Each one opens a fixed list of routes of <c>/api/v1</c>, and nothing opens
/// administration or the security of an account.
/// </summary>
[Flags]
internal enum ApiScopes
{
    None = 0,

    /// <summary>List, search, download and preview files of the home and the incoming shares.</summary>
    FilesRead = 1,

    /// <summary>Upload, create folders, move, rename and delete files.</summary>
    FilesWrite = 2,

    /// <summary>List the shares and the public links of the account.</summary>
    SharesRead = 4,

    /// <summary>List conversations and read their messages.</summary>
    ChatRead = 8,

    /// <summary>Post messages, mark conversations read and start conversations.</summary>
    ChatWrite = 16,

    /// <summary>Read the health of the server: for an administrator's monitoring token only, and alone.</summary>
    StatusRead = 32,
}

/// <summary>The names of the scopes as clients send and read them, such as <c>files:read</c>.</summary>
internal static class ApiScopeNames
{
    private static readonly (ApiScopes Scope, string Name)[] Names =
    [
        (ApiScopes.FilesRead, "files:read"),
        (ApiScopes.FilesWrite, "files:write"),
        (ApiScopes.SharesRead, "shares:read"),
        (ApiScopes.ChatRead, "chat:read"),
        (ApiScopes.ChatWrite, "chat:write"),
        (ApiScopes.StatusRead, "status:read"),
    ];

    /// <summary>The only scopes a token of a service account may carry.</summary>
    public const ApiScopes ServiceAccountScopes = ApiScopes.ChatRead | ApiScopes.ChatWrite;

    public static IEnumerable<string> All => Names.Select(entry => entry.Name);

    public static string NameOf(ApiScopes scope) => Names.First(entry => entry.Scope == scope).Name;

    /// <summary>The scopes named, or null when a name is unknown. Repeated names count once.</summary>
    public static ApiScopes? Parse(IEnumerable<string> names)
    {
        var scopes = ApiScopes.None;
        foreach (var name in names)
        {
            var match = Names.FirstOrDefault(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));
            if (match.Scope == ApiScopes.None)
            {
                return null;
            }

            scopes |= match.Scope;
        }

        return scopes;
    }

    /// <summary>The names of the scopes, always in the same order.</summary>
    public static IReadOnlyList<string> NamesOf(ApiScopes scopes) => [.. Names.Where(entry => scopes.HasFlag(entry.Scope)).Select(entry => entry.Name)];
}
