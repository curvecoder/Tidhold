namespace Tidhold.Ctl;

/// <summary>The operations of tidholdctl.</summary>
internal enum ControlVerb
{
    Update,
    Rollback,
    Status,
    Prune,
    ClearAllowedNetworks,
}

/// <summary>The allowed networks lists that allowed-networks clear empties (ADR 0039).</summary>
[Flags]
internal enum NetworkLists
{
    None = 0,
    Administration = 1,
    SignedInArea = 2,
    All = Administration | SignedInArea,
}

/// <summary>A parsed command line.</summary>
internal sealed record ControlCommand(ControlVerb Verb, string? Archive, bool RestoreDatabase, bool AllowDowngrade = false, NetworkLists NetworkLists = NetworkLists.None);

/// <summary>Reads the command line of tidholdctl.</summary>
internal static class ControlCommandLine
{
    public const string Usage = """
        Usage: tidholdctl <command>

          update <archive> [--allow-downgrade]
                                         Install the release archive, switch to it and check it. Return to the
                                         previous release if a check fails. SHA256SUMS.txt and SHA256SUMS.txt.sig
                                         must be beside it. A release older than the running one is refused unless
                                         --allow-downgrade is given.
          rollback [--restore-database]  Return to the previous release. --restore-database also puts back the
                                         database backup written by the current release before its migration.
          status                         Show the current, previous and installed releases, and the server state.
          prune                          Delete old releases beyond Tidhold:Releases:ReleasesToKeep.
          allowed-networks clear [--administration | --signed-in-area | --all]
                                         Empty the allowed networks lists kept in the database, both by default,
                                         and restart the server. For an administrator locked out from a new address.
        """;

    public static ControlCommand? Parse(IReadOnlyList<string> arguments) => arguments switch
    {
        ["update", var archive] when !archive.StartsWith('-') => new ControlCommand(ControlVerb.Update, archive, RestoreDatabase: false),
        ["update", var archive, "--allow-downgrade"] when !archive.StartsWith('-') => new ControlCommand(ControlVerb.Update, archive, RestoreDatabase: false, AllowDowngrade: true),
        ["rollback"] => new ControlCommand(ControlVerb.Rollback, null, RestoreDatabase: false),
        ["rollback", "--restore-database"] => new ControlCommand(ControlVerb.Rollback, null, RestoreDatabase: true),
        ["status"] => new ControlCommand(ControlVerb.Status, null, RestoreDatabase: false),
        ["prune"] => new ControlCommand(ControlVerb.Prune, null, RestoreDatabase: false),
        ["allowed-networks", "clear"] or ["allowed-networks", "clear", "--all"] => ClearNetworks(NetworkLists.All),
        ["allowed-networks", "clear", "--administration"] => ClearNetworks(NetworkLists.Administration),
        ["allowed-networks", "clear", "--signed-in-area"] => ClearNetworks(NetworkLists.SignedInArea),
        _ => null,
    };

    private static ControlCommand ClearNetworks(NetworkLists lists) =>
        new(ControlVerb.ClearAllowedNetworks, null, RestoreDatabase: false, NetworkLists: lists);
}
