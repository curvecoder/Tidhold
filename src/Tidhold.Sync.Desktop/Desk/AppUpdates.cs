using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Desktop.Link;
using Velopack;
using Velopack.Exceptions;
using Velopack.Locators;

namespace Tidhold.Sync.Desktop.Desk;

/// <summary>Looks for the updates of the application, and installs one once the synchronisation has ended (ADR 0060).</summary>
internal sealed partial class AppUpdates : IAppUpdates, IDisposable
{
    private readonly HttpClient _client;
    private readonly UpdateManager _manager;
    private readonly ILogger<AppUpdates> _logger;
    private readonly Action _quit;
    private VelopackAsset? _ready;
    private bool _isWanted;
    private Task<bool>? _search;
    private Task<bool>? _installation;

    /// <summary>Prepares the search. Nothing is asked for before <see cref="CheckAsync"/>.</summary>
    /// <param name="settings">Address and times.</param>
    /// <param name="logger">Journal of the failures.</param>
    /// <param name="quit">Ends the application.</param>
    public AppUpdates(SyncSettings settings, ILogger<AppUpdates> logger, Action quit)
    {
        // Redirects are followed: no password goes with these requests, and what comes back is checked.
        _client = new HttpClient(new SocketsHttpHandler { UseCookies = false, PooledConnectionLifetime = settings.ConnectionLifetime }) { Timeout = Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Tidhold-Sync", null));
        _manager = new UpdateManager(new SignedUpdateSource(_client, new Uri(settings.UpdateAddress), ReadPublicKey(), settings.RequestTimeout));
        (_logger, _quit) = (logger, quit);
    }

    public event EventHandler? Updated;

    public string Version { get; } = typeof(AppUpdates).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? string.Empty;

    public bool HasFailed { get; private set; }

    public bool CanUpdate => _manager.IsInstalled && (OperatingSystem.IsWindows() || AppImageFile.Running is not null);

    public string? ReadyVersion => _ready?.Version.ToString();

    // One at a time: the button may be used while the daily search runs.
    public Task<bool> CheckAsync(CancellationToken cancellationToken)
    {
        if (_search is null or { IsCompleted: true })
        {
            _search = SearchAsync(cancellationToken);
        }

        return _search;
    }

    // One at a time: the button is in the side bar and in the settings.
    public Task<bool> InstallAsync(CancellationToken cancellationToken)
    {
        if (_installation is null or { IsCompleted: true })
        {
            _installation = PrepareAsync(cancellationToken);
        }

        return _installation;
    }

    private async Task<bool> PrepareAsync(CancellationToken cancellationToken)
    {
        HasFailed = false;
        if (_ready is null)
        {
            return false;
        }

        if (AppImageFile.Running is { } appImage)
        {
            try
            {
                await AppImageFile.ReplaceAsync(Path.Combine(VelopackLocator.Current.PackagesDir ?? string.Empty, _ready.FileName), appImage, cancellationToken).ConfigureAwait(true);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                LogFailed(_logger, exception);
                HasFailed = true;
                return false;
            }
        }

        _isWanted = true;
        _quit();
        return true;
    }

    /// <summary>
    /// Starts the new version, or on Windows hands it over to the installer, which waits for this program to end. Call it last.
    /// </summary>
    public void InstallAfterExit()
    {
        if (!_isWanted || _ready is not { } update)
        {
            return;
        }

        if (AppImageFile.Running is { } appImage)
        {
            TryStart(() => Process.Start(new ProcessStartInfo(appImage))?.Dispose(), _logger);
        }
        else if (!TryStart(() => _manager.WaitExitThenApplyUpdates(update, silent: true, restart: true), _logger) && Environment.ProcessPath is { } program)
        {
            // The version that was running goes on, or nothing would be synchronised any more.
            TryStart(() => Process.Start(new ProcessStartInfo(program))?.Dispose(), _logger);
        }
    }

    public void Dispose() => _client.Dispose();

    /// <summary>The public key of the releases, which is part of the program.</summary>
    public static string ReadPublicKey()
    {
        using var stream = typeof(AppUpdates).Assembly.GetManifestResourceStream("release-signing.pub") ?? throw new InvalidOperationException("release-signing.pub is not in the program.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>The one to keep: a mirror that is late must not replace the version that is ready by an older one.</summary>
    internal static VelopackAsset Newest(VelopackAsset? ready, VelopackAsset found) => ready is not null && ready.Version >= found.Version ? ready : found;

    /// <summary>Runs the start of the new version. False when it failed, which the journal explains.</summary>
    internal static bool TryStart(Action start, ILogger logger)
    {
        try
        {
            start();
            return true;
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or NotInstalledException)
        {
            LogFailed(logger, exception);
            return false;
        }
    }

    private async Task<bool> SearchAsync(CancellationToken cancellationToken)
    {
        if (!CanUpdate)
        {
            return false;
        }

        try
        {
            if (await _manager.CheckForUpdatesAsync().ConfigureAwait(true) is { } update)
            {
                await _manager.DownloadUpdatesAsync(update, cancelToken: cancellationToken).ConfigureAwait(true);
                _ready = Newest(_ready, update.TargetFullRelease);
                Updated?.Invoke(this, EventArgs.Empty);
            }

            return true;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException
            or ChecksumFailedException or AcquireLockFailedException or System.Text.Json.JsonException)
        {
            LogFailed(_logger, exception);
            return false;
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Nothing moved for too long.
            LogFailed(_logger, exception);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The update could not be found, downloaded or installed.")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
