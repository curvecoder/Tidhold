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

    /// <summary>Whether what is left out goes to the trash of Tidhold.</summary>
    public bool TrashesInTidhold { get; init; }

    /// <summary>Patterns of the files to leave out or to take back.</summary>
    public IReadOnlyList<string> FilesLike { get; init; } = [];

    /// <summary>Patterns of the folders to leave out or to take back.</summary>
    public IReadOnlyList<string> FoldersLike { get; init; } = [];

    /// <summary>The only files to synchronise, or none for all.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    /// <summary>Name or id of the share an added folder goes with, or empty for the user's own files.</summary>
    public string Share { get; init; } = string.Empty;

    /// <summary>Whether the files of Tidhold replace those that differ in the folder, instead of keeping both.</summary>
    public bool IsTidholdRight { get; init; }

    public FirstComparison First => IsTidholdRight ? FirstComparison.ServerIsRight : FirstComparison.KeepsBoth;

    private const string Protected = "--protected";
    private const string OnlyHere = "--only-here";
    private const string TidholdIsRight = "--tidhold-is-right";

    public const string Usage =
        """
        Usage:
          tidhold-sync connect <server> <user name> <folder> [<folder in Tidhold>] [--tidhold-is-right] [--name <profile>]
              Links a folder to an account, with all its files or only one folder of them. The app password is asked for, or
              read from the standard input. A file that differs on both sides is kept twice. With --tidhold-is-right, the one
              of Tidhold replaces it, and the next round asks what to do with the files only this computer has.
          tidhold-sync run [--once] [--folder <folder>] [--name <profile>]
              [--agree-to-deletions <number> | --put-back <number> | --keep-unsynchronised <number>] [--protected | --only-here]
              Synchronises every linked folder until it is stopped, or once. --folder keeps to one of them. A round that
              would delete many files stops, and announces how many. Give one of the last options with that number to
              delete them on the other side too, to send or download them again, or to keep them without synchronising. --protected goes with
              the number of files changed in protected folders, and --only-here with that of the files only this computer has.
          tidhold-sync add <folder> <folder in Tidhold> [--file <name>]... [--without <path>]... [--files-like <pattern>]...
              [--folders-like <pattern>]... [--share <share>] [--tidhold-is-right] [--name <profile>]
              Also synchronises another folder of the computer, or only the files named with --file. --without leaves out a
              file or a folder of it, and the two patterns every file or every folder like them. "/" stands for all the files of Tidhold, once the main folder was removed.
              --share takes the folder from what someone shares with you, where "/" stands for all of it.
          tidhold-sync shares [--name <profile>]
              Shows what is shared with you.
          tidhold-sync list [--name <profile>]
              Shows the linked folders and what is left out of them.
          tidhold-sync change <folder> <new folder> [<folder in Tidhold>] [--name <profile>]
              Gives a linked folder another place. Move its files there first. For the main folder, "/" stands for all the
              files of Tidhold.
          tidhold-sync leave-out <folder> [<path>] [--files-like <pattern>]... [--folders-like <pattern>]...
              [--trash-in-tidhold] [--name <profile>]
              Stops synchronising a file or a folder below a linked one, or all the files or folders like a pattern, such as
              "*.tmp" or "node_modules". They stay on both sides. "/build" is only about the top of the linked folder. With
              --trash-in-tidhold, Tidhold puts its copies in its trash, and the files stay on this computer.
          tidhold-sync take-back <folder> [<path>] [--files-like <pattern>]... [--folders-like <pattern>]... [--name <profile>]
              Synchronises them again.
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
        var marks = arguments.Where(argument => argument is Protected or OnlyHere or TidholdIsRight).ToHashSet(StringComparer.Ordinal);
        var command = ParseOptions(arguments.Where(argument => !marks.Contains(argument)));
        if (command is null || marks.Count == 0)
        {
            return command;
        }

        // The first two go with a number, and nothing of a protected folder can be deleted in Tidhold.
        return marks.Count > 1 ? null : (marks.Single(), command) switch
        {
            (TidholdIsRight, { Verb: SyncVerb.Connect or SyncVerb.Add }) => command with { IsTidholdRight = true },
            (Protected, { Answer: { Choice: not DeletionChoice.DeleteToo } answer }) => command with { Answer = answer with { Kind = PendingKind.Protected } },
            (OnlyHere, { Answer: { } answer }) => command with { Answer = answer with { Kind = PendingKind.OnlyHere } },
            _ => null,
        };
    }

    private static SyncCommandLine? ParseOptions(IEnumerable<string> arguments)
    {
        var (values, files, without, only, share) = (new List<string>(), new List<string>(), new List<string>(), string.Empty, string.Empty);
        var (filesLike, foldersLike) = (new List<string>(), new List<string>());
        var (profile, once, trashes) = (SyncProfile.DefaultName, false, false);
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
                case "--files-like" when remaining.TryDequeue(out var pattern):
                    filesLike.Add(pattern);
                    break;
                case "--folders-like" when remaining.TryDequeue(out var pattern):
                    foldersLike.Add(pattern);
                    break;
                case "--share" when remaining.TryDequeue(out var shared):
                    share = shared;
                    break;
                case "--folder" when remaining.TryDequeue(out var folder):
                    only = folder;
                    break;
                case "--trash-in-tidhold":
                    trashes = true;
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

        var (isRunOnly, isAddOnly) = (once || answer is not null || only.Length > 0, files.Count + without.Count + share.Length > 0);
        if (Read(values, profile) is not { } command || !SyncProfile.IsName(profile)
            || !IsFor(command.Verb, isRunOnly, isAddOnly, trashes) || !HasItsPatterns(command, filesLike.Count + foldersLike.Count))
        {
            return null;
        }

        return command.Verb == SyncVerb.Run
            ? command with { Once = once, Answer = answer, Folder = only }
            : command with { Files = files, Without = without, Share = share, FilesLike = filesLike, FoldersLike = foldersLike, TrashesInTidhold = trashes };
    }

    private static bool IsFor(SyncVerb verb, bool isRunOnly, bool isAddOnly, bool isLeaveOutOnly) =>
        (!isRunOnly || verb == SyncVerb.Run) && (!isAddOnly || verb == SyncVerb.Add) && (!isLeaveOutOnly || verb == SyncVerb.LeaveOut);

    // Leaving out needs to be told what, by a path or by a pattern.
    private static bool HasItsPatterns(SyncCommandLine command, int patterns) => command.Verb switch
    {
        SyncVerb.Add => true,
        SyncVerb.LeaveOut or SyncVerb.TakeBack => patterns > 0 || command.Path.Length > 0,
        _ => patterns == 0,
    };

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
        ["leave-out", var folder] => new SyncCommandLine(SyncVerb.LeaveOut, profile, Folder: folder),
        ["take-back", var folder] => new SyncCommandLine(SyncVerb.TakeBack, profile, Folder: folder),
        ["take-back", var folder, var path] => new SyncCommandLine(SyncVerb.TakeBack, profile, Folder: folder) { Path = path },
        _ => null,
    };
}
