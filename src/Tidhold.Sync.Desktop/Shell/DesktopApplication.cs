using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Desktop.Desk;
using Tidhold.Sync.Desktop.Icons;
using Tidhold.Sync.Desktop.Link;
using Tidhold.Sync.Desktop.Texts;

namespace Tidhold.Sync.Desktop.Shell;

/// <summary>Joins the window, the icon near the clock and the synchronisation.</summary>
internal sealed class DesktopApplication
{
    private readonly App _application;
    private readonly IClassicDesktopStyleApplicationLifetime _lifetime;
    private readonly SyncHost _host;
    private readonly MainWindow _window = new();
    private readonly UserDesk _desk;
    private readonly AppUpdates _updates;
    private readonly TrayIcon _tray = new();
    private readonly DispatcherTimer _timer;
    private ShellViewModel _shell;
    private bool _isQuitting;

    public DesktopApplication(App application, IClassicDesktopStyleApplicationLifetime lifetime, SyncHost host, SessionStart session, ILoggerFactory loggers)
    {
        (_application, _lifetime, _host) = (application, lifetime, host);
        _desk = new UserDesk(_window, session, Rebuild, Quit);
        _updates = new AppUpdates(host.Settings, loggers.CreateLogger<AppUpdates>(), Quit);
        if (host.Settings.Language is { Length: > 0 } language)
        {
            application.ShowIn(CultureInfo.GetCultureInfo(language));
        }

        // The window is hidden, not closed: the synchronisation goes on behind it.
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _window.Closing += (_, closing) =>
        {
            closing.Cancel = !_isQuitting && closing.CloseReason is WindowCloseReason.WindowClosing or WindowCloseReason.Undefined;
            if (closing.Cancel)
            {
                _window.Hide();
            }
        };

        var hue = application.TryGetResource("Accent", application.ActualThemeVariant, out var accent) && accent is IBrush brush ? brush : Brushes.Teal;
        _window.Icon = _tray.Icon = AppIcon.Create(hue);
        _tray.Clicked += (_, _) => Show();
        TrayIcon.SetIcons(application, [_tray]);
        _shell = Build();
        _timer = new DispatcherTimer(host.Settings.RefreshInterval, DispatcherPriority.Background, (_, _) => Refresh(_shell.ShowProgress));

        // While the thread of the window still runs: a change under way goes on there. The end of the session comes here too.
        var searches = CreateSearchTimer(host.Settings, SearchUpdate);
        lifetime.Exit += (_, _) =>
        {
            // Nothing may read the links while they close.
            _timer.Stop();
            searches.Stop();
            Finish(host.DisposeAsync().AsTask());
        };
        _updates.Updated += (_, _) => Refresh(_shell.Show);
        host.Updated += (_, _) => Refresh(_shell.Show);
    }

    /// <summary>Starts the synchronisation, and shows the window unless the session started the application.</summary>
    public async Task StartAsync(bool isHidden)
    {
        _timer.Start();
        await _host.StartAsync(CancellationToken.None).ConfigureAwait(true);
        if (!isHidden || _host.Profile is null)
        {
            Show();
        }

        if (_host.Settings.CheckUpdates)
        {
            SearchUpdate();
        }
    }

    /// <summary>Installs the update the user asked for. Call it once all has ended.</summary>
    public void InstallUpdate()
    {
        _updates.InstallAfterExit();
        _updates.Dispose();
    }

    public void Show()
    {
        _window.Show();
        _window.WindowState = _window.WindowState == WindowState.Minimized ? WindowState.Normal : _window.WindowState;
        _window.Activate();
    }

    private static void Finish(Task end)
    {
        var frame = new DispatcherFrame();
        _ = end.ContinueWith(_ => frame.Continue = false, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        Dispatcher.UIThread.PushFrame(frame);
    }

    /// <summary>The timer of the searches for an update. It runs only when the settings allow them.</summary>
    internal static DispatcherTimer CreateSearchTimer(SyncSettings settings, Action search)
    {
        // The constructor that takes the action starts the timer by itself.
        var timer = new DispatcherTimer { Interval = settings.UpdateInterval, IsEnabled = settings.CheckUpdates };
        timer.Tick += (_, _) => search();
        return timer;
    }

    // Its failures are in the journal. The next search comes with the timer.
    private void SearchUpdate() => _ = _updates.CheckAsync(CancellationToken.None);

    private void Quit()
    {
        _isQuitting = true;
        _lifetime.Shutdown();
    }

    private void Refresh(Action show)
    {
        show();
        _tray.ToolTipText = _shell.Summary;
        UpdateMenu();
    }

    private ShellViewModel Build()
    {
        var shell = new ShellViewModel(_host, _desk, _updates, TimeProvider.System);
        _window.DataContext = shell;
        _tray.Menu = null;
        return shell;
    }

    private void Rebuild(CultureInfo culture)
    {
        var page = _shell.Selected is { } selected ? _shell.Pages.ToList().IndexOf(selected) : 0;
        _application.ShowIn(culture);
        _shell = Build();
        _shell.Select(page);
        Refresh(_shell.Show);
    }

    // Made again only when a line of it changes: some desktops close a menu that is replaced.
    private void UpdateMenu()
    {
        var pause = UserText.Of(_shell.IsPaused ? "tray.resume" : "tray.pause");
        if (string.Equals(_tray.Menu?.Items.OfType<NativeMenuItem>().ElementAtOrDefault(2)?.Header, pause, StringComparison.Ordinal))
        {
            return;
        }

        _tray.Menu =
        [
            Item(UserText.Of("tray.open"), Show),
            Item(UserText.Of("tray.folder"), () => _shell.OpenFolderCommand.Execute(null)),
            Item(pause, () => _shell.PauseOrResumeCommand.Execute(null)),
            new NativeMenuItemSeparator(),
            Item(UserText.Of("tray.quit"), Quit),
        ];
    }

    private static NativeMenuItem Item(string text, Action action)
    {
        var item = new NativeMenuItem(text);
        item.Click += (_, _) => action();
        return item;
    }
}
