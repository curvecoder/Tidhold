using System.Globalization;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Cli;

internal enum SyncVerb
{
    Connect,
    Run,
    Disconnect,
}

/// <summary>What the user asks on the command line.</summary>
internal sealed record SyncCommandLine(SyncVerb Verb, string Profile, bool Once = false, int AgreedDeletions = 0, string Server = "", string UserName = "", string Folder = "")
{
    public const string Usage =
        """
        Usage:
          tidhold-sync connect <server> <user name> <folder> [--name <profile>]
              Links a folder to an account. The app password is asked for, or read from the standard input.
          tidhold-sync run [--once] [--agree-to-deletions <number>] [--name <profile>]
              Synchronises until it is stopped, or once. A round that would delete many files stops unless
              --agree-to-deletions is given, with the number it announced.
          tidhold-sync disconnect [--name <profile>]
              Forgets the link and the app password. The files stay on both sides.
        """;

    /// <summary>Reads the arguments, or returns null when they are not a command.</summary>
    public static SyncCommandLine? Parse(IReadOnlyList<string> arguments)
    {
        var values = new List<string>();
        var (profile, once, agree) = (SyncProfile.DefaultName, false, 0);
        var remaining = new Queue<string>(arguments);
        while (remaining.TryDequeue(out var argument))
        {
            switch (argument)
            {
                case "--name" when remaining.TryDequeue(out var name):
                    profile = name;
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

        if (!SyncProfile.IsName(profile))
        {
            return null;
        }

        return values switch
        {
            ["connect", var server, var userName, var folder] when !once && agree == 0 => new SyncCommandLine(SyncVerb.Connect, profile, Server: server, UserName: userName, Folder: folder),
            ["run"] => new SyncCommandLine(SyncVerb.Run, profile, once, agree),
            ["disconnect"] when !once && agree == 0 => new SyncCommandLine(SyncVerb.Disconnect, profile),
            _ => null,
        };
    }
}
