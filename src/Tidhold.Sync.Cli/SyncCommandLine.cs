using System.Globalization;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Cli;

internal enum SyncVerb
{
    Connect,
    Run,
    Disconnect,
    Add,
    List,
    Change,
    Remove,
    LeaveOut,
    TakeBack,
}

/// <summary>What the user asks on the command line.</summary>
internal sealed record SyncCommandLine(SyncVerb Verb, string Profile, bool Once = false, int AgreedDeletions = 0, string Server = "", string UserName = "", string Folder = "")
{
    /// <summary>Folder of Tidhold that goes with an added one, or null when it is not said.</summary>
    public string? RemoteFolder { get; init; }

    /// <summary>New place of a folder.</summary>
    public string NewFolder { get; init; } = string.Empty;

    /// <summary>File or folder to leave out, from the top of the synchronised folder.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>The only files to synchronise, or none for all.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    public const string Usage =
        """
        Usage:
          tidhold-sync connect <server> <user name> <folder> [--name <profile>]
              Links a folder to an account. The app password is asked for, or read from the standard input.
          tidhold-sync run [--once] [--folder <folder>] [--agree-to-deletions <number>] [--name <profile>]
              Synchronises every linked folder until it is stopped, or once. --folder keeps to one of them. A round that
              would delete many files stops unless --agree-to-deletions is given, with the number it announced.
          tidhold-sync add <folder> <folder in Tidhold> [--file <name>]... [--name <profile>]
              Also synchronises another folder of the computer, or only the files named with --file.
          tidhold-sync list [--name <profile>]
              Shows the linked folders and what is left out of them.
          tidhold-sync change <folder> <new folder> [<folder in Tidhold>] [--name <profile>]
              Gives a linked folder another place. Move its files there first.
          tidhold-sync leave-out <folder> <path> [--name <profile>]
              Stops synchronising a file or a folder below a linked one. It stays on both sides.
          tidhold-sync take-back <folder> <path> [--name <profile>]
              Synchronises it again.
          tidhold-sync remove <folder> [--name <profile>]
              Forgets an added folder. The files stay on both sides.
          tidhold-sync disconnect [--name <profile>]
              Forgets the link, the added folders and the app password. The files stay on both sides.
        """;

    /// <summary>Reads the arguments, or returns null when they are not a command.</summary>
    public static SyncCommandLine? Parse(IReadOnlyList<string> arguments)
    {
        var (values, files, only) = (new List<string>(), new List<string>(), string.Empty);
        var (profile, once, agree) = (SyncProfile.DefaultName, false, 0);
        var remaining = new Queue<string>(arguments);
        while (remaining.TryDequeue(out var argument))
        {
            switch (argument)
            {
                case "--name" when remaining.TryDequeue(out var name):
                    profile = name;
                    break;
                case "--file" when remaining.TryDequeue(out var file):
                    files.Add(file);
                    break;
                case "--folder" when remaining.TryDequeue(out var folder):
                    only = folder;
                    break;
                case "--once":
                    once = true;
                    break;
                case "--agree-to-deletions" when remaining.TryDequeue(out var number) && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out agree):
                    break;
                case var _ when argument.StartsWith('-'):
                    return null;
                default:
                    values.Add(argument);
                    break;
            }
        }

        var command = Read(values, profile);
        var isRun = command?.Verb == SyncVerb.Run;
        if (command is null || !SyncProfile.IsName(profile) || (!isRun && (once || agree > 0 || only.Length > 0)) || (files.Count > 0 && command.Verb != SyncVerb.Add))
        {
            return null;
        }

        return isRun ? command with { Once = once, AgreedDeletions = agree, Folder = only } : command with { Files = files };
    }

    private static SyncCommandLine? Read(List<string> values, string profile) => values switch
    {
        ["connect", var server, var userName, var folder] => new SyncCommandLine(SyncVerb.Connect, profile, Server: server, UserName: userName, Folder: folder),
        ["run"] => new SyncCommandLine(SyncVerb.Run, profile),
        ["disconnect"] => new SyncCommandLine(SyncVerb.Disconnect, profile),
        ["list"] => new SyncCommandLine(SyncVerb.List, profile),
        ["add", var folder, var remote] => new SyncCommandLine(SyncVerb.Add, profile, Folder: folder) { RemoteFolder = remote },
        ["change", var folder, var place] => new SyncCommandLine(SyncVerb.Change, profile, Folder: folder) { NewFolder = place },
        ["change", var folder, var place, var remote] => new SyncCommandLine(SyncVerb.Change, profile, Folder: folder) { NewFolder = place, RemoteFolder = remote },
        ["remove", var folder] => new SyncCommandLine(SyncVerb.Remove, profile, Folder: folder),
        ["leave-out", var folder, var path] => new SyncCommandLine(SyncVerb.LeaveOut, profile, Folder: folder) { Path = path },
        ["take-back", var folder, var path] => new SyncCommandLine(SyncVerb.TakeBack, profile, Folder: folder) { Path = path },
        _ => null,
    };
}
