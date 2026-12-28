using System.Globalization;
using Tidhold.Sync.Planning;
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
    Shares,
    Password,
}

/// <summary>What the user asks on the command line.</summary>
internal sealed record SyncCommandLine(SyncVerb Verb, string Profile, bool Once = false, DeletionAnswer? Answer = null, string Server = "", string UserName = "", string Folder = "")
{
    /// <summary>Folder of Tidhold that goes with an added one, or null when it is not said.</summary>
    public string? RemoteFolder { get; init; }

    /// <summary>New place of a folder.</summary>
    public string NewFolder { get; init; } = string.Empty;

    /// <summary>File or folder to leave out, from the top of the synchronised folder.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>Files and folders an added one leaves out from the start.</summary>
    public IReadOnlyList<string> Without { get; init; } = [];

    /// <summary>The only files to synchronise, or none for all.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>Name or id of the share an added folder goes with, or empty for the user's own files.</summary>
    public string Share { get; init; } = string.Empty;

    public const string Usage =
        """
        Usage:
          tidhold-sync connect <server> <user name> <folder> [<folder in Tidhold>] [--name <profile>]
              Links a folder to an account, with all its files or only one folder of them. The app password is asked for, or
              read from the standard input.
          tidhold-sync run [--once] [--folder <folder>] [--name <profile>]
              [--agree-to-deletions <number> | --put-back <number> | --keep-unsynchronised <number>]
              Synchronises every linked folder until it is stopped, or once. --folder keeps to one of them. A round that
              would delete many files stops, and announces how many. Give one of the last options with that number to
              delete them on the other side too, to send or download them again, or to keep them without synchronising.
          tidhold-sync add <folder> <folder in Tidhold> [--file <name>]... [--without <path>]... [--share <share>]
              [--name <profile>]
              Also synchronises another folder of the computer, or only the files named with --file. --without leaves out a
              file or a folder of it. "/" stands for all the files of Tidhold, once the main folder was removed.
              --share takes the folder from what someone shares with you, where "/" stands for all of it.
          tidhold-sync shares [--name <profile>]
              Shows what is shared with you.
          tidhold-sync list [--name <profile>]
              Shows the linked folders and what is left out of them.
          tidhold-sync change <folder> <new folder> [<folder in Tidhold>] [--name <profile>]
              Gives a linked folder another place. Move its files there first. For the main folder, "/" stands for all the
              files of Tidhold.
          tidhold-sync leave-out <folder> <path> [--name <profile>]
              Stops synchronising a file or a folder below a linked one. It stays on both sides.
          tidhold-sync take-back <folder> <path> [--name <profile>]
              Synchronises it again.
          tidhold-sync remove <folder> [--name <profile>]
              Stops synchronising one folder of several. The files stay on both sides.
          tidhold-sync password [--name <profile>]
              Takes a new app password, for all the linked folders, when the old one was revoked. Asked for as by connect.
          tidhold-sync disconnect [--name <profile>]
              Forgets the link, the added folders and the app password. The files stay on both sides.
        """;

    /// <summary>Reads the arguments, or returns null when they are not a command.</summary>
    public static SyncCommandLine? Parse(IReadOnlyList<string> arguments)
    {
        var (values, files, without, only, share) = (new List<string>(), new List<string>(), new List<string>(), string.Empty, string.Empty);
        var (profile, once) = (SyncProfile.DefaultName, false);
        DeletionAnswer? answer = null;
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
                case "--without" when remaining.TryDequeue(out var path):
                    without.Add(path);
                    break;
                case "--share" when remaining.TryDequeue(out var shared):
                    share = shared;
                    break;
                case "--folder" when remaining.TryDequeue(out var folder):
                    only = folder;
                    break;
                case "--once":
                    once = true;
                    break;
                case var _ when answer is null && ChoiceOf(argument) is { } choice && remaining.TryDequeue(out var number) && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var count):
                    answer = new DeletionAnswer(choice, count);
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
        if (command is null || !SyncProfile.IsName(profile) || (!isRun && (once || answer is not null || only.Length > 0)) || (files.Count + without.Count + share.Length > 0 && command.Verb != SyncVerb.Add))
        {
            return null;
        }

        return isRun ? command with { Once = once, Answer = answer, Folder = only } : command with { Files = files, Without = without, Share = share };
    }

    private static DeletionChoice? ChoiceOf(string option) => option switch
    {
        "--agree-to-deletions" => DeletionChoice.DeleteToo,
        "--put-back" => DeletionChoice.PutBack,
        "--keep-unsynchronised" => DeletionChoice.LeaveOut,
        _ => null,
    };

    private static SyncCommandLine? Read(List<string> values, string profile) => values switch
    {
        ["connect", var server, var userName, var folder] => new SyncCommandLine(SyncVerb.Connect, profile, Server: server, UserName: userName, Folder: folder),
        ["connect", var server, var userName, var folder, var remote] => new SyncCommandLine(SyncVerb.Connect, profile, Server: server, UserName: userName, Folder: folder) { RemoteFolder = remote },
        ["run"] => new SyncCommandLine(SyncVerb.Run, profile),
        ["disconnect"] => new SyncCommandLine(SyncVerb.Disconnect, profile),
        ["password"] => new SyncCommandLine(SyncVerb.Password, profile),
        ["shares"] => new SyncCommandLine(SyncVerb.Shares, profile),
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
