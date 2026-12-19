namespace Tidhold.Ctl;

/// <summary>The operations of tidholdctl.</summary>
internal enum ControlVerb
{
    Update,
    Rollback,
    Status,
    Prune,
}

/// <summary>A parsed command line.</summary>
internal sealed record ControlCommand(ControlVerb Verb, string? Archive, bool RestoreDatabase);

/// <summary>Reads the command line of tidholdctl.</summary>
internal static class ControlCommandLine
{
    public const string Usage = """
        Usage: tidholdctl <command>

          update <archive>               Install the release archive, switch to it and check it; return to the
                                         previous release if a check fails. SHA256SUMS.txt must be beside it.
          rollback [--restore-database]  Return to the previous release. --restore-database also puts back the
                                         database backup written by the current release before its migration.
          status                         Show the current, previous and installed releases, and the server state.
          prune                          Delete old releases beyond Tidhold:Releases:ReleasesToKeep.
        """;

    public static ControlCommand? Parse(IReadOnlyList<string> arguments) => arguments switch
    {
        ["update", var archive] when !archive.StartsWith('-') => new ControlCommand(ControlVerb.Update, archive, RestoreDatabase: false),
        ["rollback"] => new ControlCommand(ControlVerb.Rollback, null, RestoreDatabase: false),
        ["rollback", "--restore-database"] => new ControlCommand(ControlVerb.Rollback, null, RestoreDatabase: true),
        ["status"] => new ControlCommand(ControlVerb.Status, null, RestoreDatabase: false),
        ["prune"] => new ControlCommand(ControlVerb.Prune, null, RestoreDatabase: false),
        _ => null,
    };
}
