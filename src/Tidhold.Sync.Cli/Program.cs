using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Cli;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;

// Composition root and presentation of the tool: the only place that touches the console (charter Rule 9).
var command = SyncCommandLine.Parse(args);
if (command is null)
{
    await Console.Error.WriteLineAsync(SyncCommandLine.Usage).ConfigureAwait(false);
    return 2;
}

SyncPlaces places;
Tidhold.Sync.SyncSettings settings;
try
{
    places = SyncPlaces.OfThisUser();
    settings = SettingsLoader.Load(places);
    places = places.With(settings);
}
catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or FormatException)
{
    await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
    return 2;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, cancel) =>
{
    cancel.Cancel = true;
    stop.Cancel();
};

// systemd stops a service with SIGTERM, and a closed terminal sends SIGHUP. Ended without them, the next start would take the
// stop for a power cut.
using var terminated = PosixSignalRegistration.Create(PosixSignal.SIGTERM, StopCleanly);
using var closed = PosixSignalRegistration.Create(PosixSignal.SIGHUP, StopCleanly);
using var loggers = LoggerFactory.Create(logging => logging.AddSimpleConsole(options => options.SingleLine = true).SetMinimumLevel(LogLevel.Warning));
var commands = new SyncCommands(places, settings, server => HttpSyncServer.CreateHandler(settings, server), AskPassword, Console.Out, TimeProvider.System, loggers);
return await commands.RunAsync(command, stop.Token).ConfigureAwait(false);

void StopCleanly(PosixSignalContext signal)
{
    signal.Cancel = true;
    stop.Cancel();
}

// Read without showing it, and never from the command line, where other users of the computer could see it.
static string AskPassword()
{
    if (Console.IsInputRedirected)
    {
        return (Console.In.ReadLine() ?? string.Empty).Trim();
    }

    Console.Write("App password: ");
    var typed = new StringBuilder();
    while (Console.ReadKey(intercept: true) is { Key: not ConsoleKey.Enter } key)
    {
        if (key.Key == ConsoleKey.Backspace)
        {
            typed.Length = Math.Max(0, typed.Length - 1);
        }
        else
        {
            typed.Append(key.KeyChar);
        }
    }

    Console.WriteLine();
    return typed.ToString().Trim();
}
