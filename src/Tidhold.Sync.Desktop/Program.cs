using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Desktop.Desk;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Shell;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Desktop;

internal static partial class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // The entry point may wait: the lifetime of the window needs the thread the system gave to it.
        var single = new SingleInstance($"tidhold-sync-{Environment.UserName}", SyncSettings.InstanceAnswerTime);
        if (single.ShowOtherAsync(CancellationToken.None).GetAwaiter().GetResult())
        {
            return 0;
        }

        using var stop = new CancellationTokenSource();
        SyncHost? host = null;
        ILoggerFactory? loggers = null;
        var (listening, starting) = (Task.CompletedTask, Task.CompletedTask);
        var builder = AppBuilder.Configure(() => new App { OnReady = Compose }).UsePlatformDetect().LogToTrace();
        var code = builder.StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        stop.Cancel();

        // Ended without it, the next start would take the end of the session for a power cut.
        Task.Run(EndAsync).GetAwaiter().GetResult();
        return code;

        async Task EndAsync()
        {
            // First, whatever the rest did: the window may have ended without closing the state.
            if (host is not null)
            {
                await host.DisposeAsync().ConfigureAwait(false);
            }

            loggers?.Dispose();
            await listening.ConfigureAwait(false);

            // A start still waiting for the window would never end.
            await (starting.IsCompleted ? starting : Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        void Compose(App application)
        {
            if (application.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime)
            {
                return;
            }

            try
            {
                var places = SyncPlaces.OfThisUser();
                loggers = OpenJournal(places);
                host = new SyncHost(places, HttpSyncServer.CreateHandler, action => Dispatcher.UIThread.Post(action), loggers);
            }
            catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or FormatException)
            {
                ShowProblem(lifetime, exception.Message);
                return;
            }

            EndOnUnexpected(lifetime, loggers);
            var desktop = new DesktopApplication(application, lifetime, host, StartOfThisProgram());
            listening = single.ListenAsync(() => Dispatcher.UIThread.Post(desktop.Show), stop.Token);
            starting = Dispatcher.UIThread.InvokeAsync(() => desktop.StartAsync(args.Contains(SessionStart.HiddenArgument, StringComparer.Ordinal)));
        }
    }

    /// <summary>Called by the previewer of Visual Studio, by this name.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    private static SessionStart StartOfThisProgram() => new(
        Environment.ProcessPath ?? string.Empty,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "autostart"));

    private static LoggerFactory OpenJournal(SyncPlaces places)
    {
        var journal = new JournalFile(Path.Combine(places.Data, "journal.log"), SettingsLoader.Load(places).JournalBytes, TimeProvider.System);
        return new LoggerFactory([journal]);
    }

    // A defect ends the application, but through its usual end: left open, the state would look cut at the next start.
    private static void EndOnUnexpected(IClassicDesktopStyleApplicationLifetime lifetime, ILoggerFactory loggers)
    {
        var logger = loggers.CreateLogger<App>();
        Dispatcher.UIThread.UnhandledException += (_, failure) =>
        {
            failure.Handled = true;
            if (failure.Exception is OperationCanceledException)
            {
                // A change given up because the application ends.
                return;
            }

            LogUnexpected(logger, failure.Exception);
            lifetime.Shutdown(1);
        };
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "The application ends because of a defect.")]
    private static partial void LogUnexpected(ILogger logger, Exception exception);

    private static void ShowProblem(IClassicDesktopStyleApplicationLifetime lifetime, string message)
    {
        var window = new ProblemWindow { DataContext = message };
        window.Closed += (_, _) => lifetime.Shutdown(1);
        window.Show();
    }
}
