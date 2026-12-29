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
using Velopack;

namespace Tidhold.Sync.Desktop;

internal static partial class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        AnswerInstaller();

        // The entry point may wait: the lifetime of the window needs the thread the system gave to it.
        var single = new SingleInstance($"tidhold-sync-{Environment.UserName}", SyncSettings.InstanceAnswerTime);
        if (single.ShowOtherAsync(CancellationToken.None).GetAwaiter().GetResult())
        {
            return 0;
        }

        using var stop = new CancellationTokenSource();
        SyncHost? host = null;
        ILoggerFactory? loggers = null;
        DesktopApplication? desktop = null;
        var (listening, starting) = (Task.CompletedTask, Task.CompletedTask);
        var builder = AppBuilder.Configure(() => new App { OnReady = Compose }).UsePlatformDetect().LogToTrace();
        var usesGraphicsCard = UsesGraphicsCard();
        builder.With(WindowDrawing.OnWindows(usesGraphicsCard)).With(WindowDrawing.OnLinux(usesGraphicsCard));
        var code = builder.StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
        stop.Cancel();

        // Ended without it, the next start would take the end of the session for a power cut.
        Task.Run(EndAsync).GetAwaiter().GetResult();
        desktop?.InstallUpdate();
        loggers?.Dispose();
        return code;

        async Task EndAsync()
        {
            // First, whatever the rest did: the window may have ended without closing the state.
            if (host is not null)
            {
                await host.DisposeAsync().ConfigureAwait(false);
            }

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

            if (Open(out var problem) is not { } opened)
            {
                ShowProblem(lifetime, problem);
                return;
            }

            (host, loggers) = opened;
            EndOnUnexpected(lifetime, loggers);
            var shown = desktop = new DesktopApplication(application, lifetime, host, StartOfThisProgram(), loggers);
            listening = single.ListenAsync(() => Dispatcher.UIThread.Post(shown.Show), stop.Token);
            starting = Dispatcher.UIThread.InvokeAsync(() => shown.StartAsync(args.Contains(SessionStart.HiddenArgument, StringComparer.Ordinal)));
        }
    }

    // First of all: the installer runs the program for a moment too, and expects it to end there.
    private static void AnswerInstaller()
    {
        // An update is installed when the user asks for it only, once the synchronisation has ended.
        var installer = VelopackApp.Build().SetAutoApplyOnStartup(false);
        if (OperatingSystem.IsWindows())
        {
            installer.OnBeforeUninstallFastCallback(_ => StartOfThisProgram().Set(false));
        }
        else if (OperatingSystem.IsLinux() && AppImageFile.Running is not null)
        {
            installer.SetLocator(new AppImageLocator(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "tidhold-sync", "updates")));
        }

        installer.Run();
    }

    /// <summary>Called by the previewer of Visual Studio, by this name.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();

    // An AppImage runs from a folder that changes each time. It names its own file in this variable.
    private static SessionStart StartOfThisProgram() => new(
        AppImageFile.Running ?? Environment.ProcessPath ?? string.Empty,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify), "autostart"));

    // The file is wrong, or the system refuses it: another program holds it, or its rights changed.
    private static bool IsAboutSettings(Exception exception) => exception
        is InvalidDataException or InvalidOperationException or FormatException or IOException or UnauthorizedAccessException;

    // Asked before there is a window, which could not show a problem yet.
    private static bool UsesGraphicsCard()
    {
        try
        {
            return SettingsLoader.Load(SyncPlaces.OfThisUser()).UseGraphicsCard;
        }
        catch (Exception exception) when (IsAboutSettings(exception))
        {
            // Settings that cannot be read are told by the window, which then opens with the usual drawing.
            return false;
        }
    }

    private static (SyncHost Host, ILoggerFactory Loggers)? Open(out string problem)
    {
        problem = string.Empty;
        try
        {
            var places = SyncPlaces.OfThisUser();
            var loggers = OpenJournal(places);
            return (new SyncHost(places, HttpSyncServer.CreateHandler, action => Dispatcher.UIThread.Post(action), loggers), loggers);
        }
        catch (Exception exception) when (IsAboutSettings(exception))
        {
            problem = exception.Message;
            return null;
        }
    }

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
