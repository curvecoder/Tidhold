using Tidhold.Server.Data;

namespace Tidhold.Server.Access;

/// <summary>Names of the allowed networks lists in the API, the security log, the activity feed and the clear request file.</summary>
internal static class AllowedNetworkListName
{
    public const string Administration = "administration";

    public const string SignedInArea = "signed-in-area";

    public static string Of(AllowedNetworkList list) => list switch
    {
        AllowedNetworkList.Administration => Administration,
        AllowedNetworkList.SignedInArea => SignedInArea,
        _ => throw new ArgumentOutOfRangeException(nameof(list), list, "An allowed networks list without a name."),
    };

    /// <summary>The list a name stands for, or null when the name is none of them.</summary>
    public static AllowedNetworkList? Parse(string name) => name.Trim() switch
    {
        Administration => AllowedNetworkList.Administration,
        SignedInArea => AllowedNetworkList.SignedInArea,
        _ => null,
    };
}
