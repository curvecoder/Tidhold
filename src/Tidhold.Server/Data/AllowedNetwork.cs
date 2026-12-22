namespace Tidhold.Server.Data;

/// <summary>Which part of the server an allowed network opens (ADR 0039).</summary>
internal enum AllowedNetworkList
{
    /// <summary>Administration answers only to these networks, unless the settings file names its own.</summary>
    Administration = 1,

    /// <summary>Sign-in and every page and request of a signed-in user answer only to these networks.</summary>
    SignedInArea = 2,
}

/// <summary>One network of an allowed networks list, set by an administrator (ADR 0039).</summary>
internal sealed class AllowedNetwork
{
    public long Id { get; init; }

    public AllowedNetworkList List { get; init; }

    /// <summary>Network in CIDR form. A single address is stored with its full prefix.</summary>
    public required string Network { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}
