using Tidhold.Ctl.Backups;

namespace Tidhold.Ctl;

/// <summary>The operations of tidholdctl.</summary>
internal enum ControlVerb
{
    Update,
    Rollback,
    Status,
    Prune,
    ClearAllowedNetworks,
    Lockdown,
    LiftLockdown,
    RecoverAdministrator,
    Backup,
    ListBackups,
    EnableBackups,
    DisableBackups,
    MarkScheduleOn,
    MarkScheduleOff,
    Restore,
    RestoreFiles,
    ImportNextcloud,
    ImportNextcloudFiles,
    CanUpdateTo,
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
internal sealed record ControlCommand(
    ControlVerb Verb,
    string? Archive,
    bool RestoreDatabase,
    bool AllowDowngrade = false,
    NetworkLists NetworkLists = NetworkLists.None,
    string? UserName = null,
    bool MakeAdministrator = false,
    string? Copy = null,
    bool Force = false,
    string? Address = null,
    string? Into = null,
    bool AllowHttp = false,
    string? Version = null);

/// <summary>Reads the command line of tidholdctl.</summary>
internal static class ControlCommandLine
{
    public const string Usage = """
        Usage: tidholdctl <command>

          update                         Find the latest release, download it, check its signature and install it.
                                         When it already runs, check its sandbox and its Office previews.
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
          lockdown [--lift]              For a suspected compromise: sign everyone out, revoke app passwords and
                                         pending account links, suspend public links and let only administrators
                                         sign in, then restart the server. --lift ends the lockdown.
          recover-admin <user-name> [--make-administrator]
                                         Remove the password, second factors and passkeys of an administrator account,
                                         sign it out everywhere and print a one-time link to choose a new password.
                                         --make-administrator also makes the account an administrator.
          backup                         Copy the database, the files of every storage location, the keys and the
                                         settings to Tidhold:Backups:Destination, check the copy and remove the
                                         oldest copies beyond Tidhold:Backups:CopiesToKeep.
          backup --list | backups        Show the copies with their date, size and check result.
          backup --enable | --disable    Turn the scheduled backup on (Tidhold:Backups:Schedule) or off.
          restore <copy> [--force]       Stop the server, put the copy back, keeping what it replaces aside, then
                                         start the server and check it. A copy that failed its check is refused
                                         unless --force is given.
          import-nextcloud <address> <nextcloud-user> [--into <user-name>] [--allow-http]
                                         Create the Tidhold account of a Nextcloud account, or fill the one named by
                                         --into, with its calendars, address books and files. Asks for an app
                                         password of the account, or reads TIDHOLD_NEXTCLOUD_PASSWORD. Prints a
                                         one-time link to choose the password of a new account. Runs again without
                                         copying twice. --allow-http accepts a Nextcloud reached over plain http.
        """;

    public static ControlCommand? Parse(IReadOnlyList<string> arguments) => arguments switch
    {
        ["update"] => Plain(ControlVerb.Update),
        ["update", var archive] when !archive.StartsWith('-') => new ControlCommand(ControlVerb.Update, archive, RestoreDatabase: false),
        ["update", var archive, "--allow-downgrade"] when !archive.StartsWith('-') => new ControlCommand(ControlVerb.Update, archive, RestoreDatabase: false, AllowDowngrade: true),

        // Asked by get-tidhold.sh before it downloads or changes anything (ADR 0064). Left out of the usage on purpose.
        ["can-update-to", var version] => new ControlCommand(ControlVerb.CanUpdateTo, null, RestoreDatabase: false, Version: version),
        ["rollback"] => new ControlCommand(ControlVerb.Rollback, null, RestoreDatabase: false),
        ["rollback", "--restore-database"] => new ControlCommand(ControlVerb.Rollback, null, RestoreDatabase: true),
        ["status"] => new ControlCommand(ControlVerb.Status, null, RestoreDatabase: false),
        ["prune"] => new ControlCommand(ControlVerb.Prune, null, RestoreDatabase: false),
        ["allowed-networks", "clear"] or ["allowed-networks", "clear", "--all"] => ClearNetworks(NetworkLists.All),
        ["allowed-networks", "clear", "--administration"] => ClearNetworks(NetworkLists.Administration),
        ["allowed-networks", "clear", "--signed-in-area"] => ClearNetworks(NetworkLists.SignedInArea),
        ["lockdown"] => new ControlCommand(ControlVerb.Lockdown, null, RestoreDatabase: false),
        ["lockdown", "--lift"] => new ControlCommand(ControlVerb.LiftLockdown, null, RestoreDatabase: false),
        ["recover-admin", var userName] when !userName.StartsWith('-') => Recover(userName, makeAdministrator: false),
        ["recover-admin", var userName, "--make-administrator"] when !userName.StartsWith('-') => Recover(userName, makeAdministrator: true),
        ["backup"] => Plain(ControlVerb.Backup),
        ["backup", "--list"] or ["backups"] => Plain(ControlVerb.ListBackups),
        ["backup", "--enable"] => Plain(ControlVerb.EnableBackups),
        ["backup", "--disable"] => Plain(ControlVerb.DisableBackups),
        ["backup", BackupScheduler.ScheduleOn] => Plain(ControlVerb.MarkScheduleOn),
        ["backup", BackupScheduler.ScheduleOff] => Plain(ControlVerb.MarkScheduleOff),
        ["restore", var copy] when !copy.StartsWith('-') => Restore(ControlVerb.Restore, copy, force: false),
        ["restore", var copy, "--force"] when !copy.StartsWith('-') => Restore(ControlVerb.Restore, copy, force: true),

        // The part of a restore that runs as the service account, started by restore. Left out of the usage on purpose.
        ["restore-files", var copy] when !copy.StartsWith('-') => Restore(ControlVerb.RestoreFiles, copy, force: false),
        ["restore-files", var copy, "--force"] when !copy.StartsWith('-') => Restore(ControlVerb.RestoreFiles, copy, force: true),
        ["import-nextcloud", var address, var user, ..] when !address.StartsWith('-') && !user.StartsWith('-') =>
            Import(ControlVerb.ImportNextcloud, address, user, arguments.Skip(3)),
        ["import-nextcloud-files", var address, var user, ..] when !address.StartsWith('-') && !user.StartsWith('-') =>
            Import(ControlVerb.ImportNextcloudFiles, address, user, arguments.Skip(3)),
        _ => null,
    };

    // The part of an import that runs as the service account, import-nextcloud-files, is started by import-nextcloud and left
    // out of the usage on purpose. No option takes the password: a command line is visible to every account of the machine.
    private static ControlCommand? Import(ControlVerb verb, string address, string user, IEnumerable<string> options)
    {
        string? into = null;
        var allowHttp = false;
        var remaining = new Queue<string>(options);
        while (remaining.TryDequeue(out var option))
        {
            switch (option)
            {
                case "--allow-http" when !allowHttp:
                    allowHttp = true;
                    break;
                case "--into" when into is null && remaining.TryPeek(out var name) && !name.StartsWith('-'):
                    into = remaining.Dequeue();
                    break;
                default:
                    return null;
            }
        }

        return new ControlCommand(verb, null, RestoreDatabase: false, UserName: user, Address: address, Into: into, AllowHttp: allowHttp);
    }

    private static ControlCommand Plain(ControlVerb verb) => new(verb, null, RestoreDatabase: false);

    private static ControlCommand Restore(ControlVerb verb, string copy, bool force) =>
        new(verb, null, RestoreDatabase: false, Copy: copy, Force: force);

    private static ControlCommand Recover(string userName, bool makeAdministrator) =>
        new(ControlVerb.RecoverAdministrator, null, RestoreDatabase: false, UserName: userName, MakeAdministrator: makeAdministrator);

    private static ControlCommand ClearNetworks(NetworkLists lists) =>
        new(ControlVerb.ClearAllowedNetworks, null, RestoreDatabase: false, NetworkLists: lists);
}
