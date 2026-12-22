namespace Tidhold.Server.Access;

/// <summary>The allowed networks lists as the administration shows them (ADR 0039).</summary>
/// <param name="Administration">Networks administration answers from, those of the settings file when it names some.</param>
/// <param name="AdministrationFromSettingsFile">True when the settings file names the administration networks, which then cannot be changed here.</param>
/// <param name="SignedInArea">Networks sign-in and the signed-in area answer from. Empty lets everyone in.</param>
/// <param name="YourAddress">The administrator's own address as the server sees it, which a list must contain.</param>
/// <param name="MaximumEntries">Networks one list may hold.</param>
internal sealed record AllowedNetworksView(
    IReadOnlyList<string> Administration, bool AdministrationFromSettingsFile, IReadOnlyList<string> SignedInArea, string YourAddress, int MaximumEntries);

/// <summary>A new content for one list. An empty list lets everyone in.</summary>
internal sealed record AllowedNetworksChange(IReadOnlyList<string>? Networks);

/// <summary>Who changes a list, for the security log and the activity feed.</summary>
/// <param name="By">User name, or tidholdctl.</param>
/// <param name="ActorId">Account that made the change, or null for tidholdctl.</param>
/// <param name="ClientAddress">Address of the client, or null for tidholdctl.</param>
/// <param name="Path">Request path, or the name of the tool.</param>
internal sealed record AllowedNetworksAuthor(string By, Guid? ActorId, System.Net.IPAddress? ClientAddress, string Path);
