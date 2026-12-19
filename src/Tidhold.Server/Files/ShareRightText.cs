using Tidhold.Server.Data;

namespace Tidhold.Server.Files;

/// <summary>The words the API uses for rights and access levels.</summary>
internal static class ShareRightText
{
    private static readonly Dictionary<string, ShareRight> Rights = new(StringComparer.Ordinal)
    {
        ["read"] = ShareRight.Read,
        ["write"] = ShareRight.Write,
        ["manage"] = ShareRight.Manage,
    };

    public static ShareRight? Parse(string? text) => text is not null && Rights.TryGetValue(text, out var right) ? right : null;

    public static string Of(ShareRight right) => Of((SpaceAccess)right);

    public static string Of(SpaceAccess access) => access switch
    {
        SpaceAccess.Read => "read",
        SpaceAccess.Write => "write",
        SpaceAccess.Manage => "manage",
        _ => "owner",
    };
}
