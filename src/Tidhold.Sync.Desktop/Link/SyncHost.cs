using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>Runs the linked folders behind the window, and stops them for what cannot be changed while they run.</summary>
/// <param name="usual">Folders of the user, before the settings move the state.</param>
/// <param name="createHandler">Makes the connection to a server.</param>
/// <param name="toWindow">Runs an action on the thread of the window.</param>
/// <param name="loggers">Journal of the application.</param>
internal sealed partial class SyncHost(SyncPlaces usual, Func<SyncSettings, Uri, HttpMessageHandler> createHandler, Action<Action> toWindow, ILoggerFactory loggers) : ISyncHost, IAsyncDisposable
{
    private const string MainLink = SyncProfile.DefaultName;

    private readonly ILogger<SyncHost> _logger = loggers.CreateLogger<SyncHost>();

    // One start, stop or change at a time: two quick clicks must not open a link twice.
    private readonly SemaphoreSlim _gate = new(1, 1);

    // Held while files left out go to the trash of Tidhold, which may take an hour. What could synchronise them again waits:
    // their deletion would reach this computer. Always taken before the gate.
    private readonly SemaphoreSlim _choices = new(1, 1);
    private CancellationTokenSource? _trashing;
    private int _waitingForTrash;
    private readonly CancellationTokenSource _life = new();
    private Task? _retries;
    private Task? _exchanges;
    private IReadOnlyList<SyncLink> _links = [];

    // The main link, which keeps the account once its folder is removed.
    private SyncProfile? _account;

    public event EventHandler? Updated;

    public SyncProfile? Profile => Find(MainLink)?.Profile ?? _account;

    public IReadOnlyList<ISyncLink> Links => _links;

    public string? Failure { get; private set; }

    public bool IsWaitingForTrash => _trashing is not null && _waitingForTrash > 0;

    public SyncSettings Settings { get; private set; } = SettingsLoader.Load(usual);

    public string StateFolder => Places.Data;

    private SyncPlaces Places => usual.With(Settings);

    private ProfileLinker Linker => new(Places, Settings, server => createHandler(Settings, server), loggers, ReleaseAsync);

    /// <summary>Starts the links the user already made.</summary>
    public Task StartAsync(CancellationToken cancellationToken) => AloneAsync(async token =>
    {
        try
        {
            await LoadAsync(token).ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            LogUnreadable(exception);
            Failure = exception.Message;
        }

        await OpenAsync().ConfigureAwait(true);
        _retries ??= RetryAsync();
        _exchanges ??= RepeatExchangesAsync();
        return true;
    }, cancellationToken);

    // The keyring of the session answers a little after the application starts, or a program held the state for a moment. The
    // window is usually hidden then, and nobody would see that nothing is synchronised.
    private async Task RetryAsync()
    {
        while (!_life.IsCancellationRequested)
        {
            await Task.Delay(Settings.RetryDelay, _life.Token).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
            if (_life.IsCancellationRequested || !_links.Any(link => link.HasFailed))
            {
                continue;
            }

            try
            {
                await AloneAsync(async _ =>
                {
                    foreach (var link in _links.Where(link => link.HasFailed))
                    {
                        await link.CloseAsync().ConfigureAwait(true);
                    }

                    await OpenAsync().ConfigureAwait(true);
                    return true;
                }, CancellationToken.None).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (_life.IsCancellationRequested)
            {
                // The application ends.
                return;
            }
        }
    }

    public Task<LinkProblem?> ConnectAsync(string server, string userName, string folder, string password, CancellationToken cancellationToken, string remoteFolder = "", FirstComparison first = FirstComparison.KeepsBoth, IReadOnlyList<ComputerChoices>? taken = null) => WithChoicesAsync(either => AloneAsync(async token =>
    {
        var (link, problem) = await Linker.ConnectAsync(MainLink, server, userName, folder, () => password, token, remoteFolder, first, taken).ConfigureAwait(true);
        if (link is not null)
        {
            Failure = null;
            await LoadAsync(token).ConfigureAwait(true);
            await OpenAsync().ConfigureAwait(true);
            _ = ExchangeChoicesAsync();
        }

        return problem;
    }, either), cancellationToken);

    public Task PauseAsync(string? link = null) => AloneAsync(async _ =>
    {
        foreach (var chosen in Chosen(link))
        {
            chosen.IsPaused = true;
            await chosen.CloseAsync().ConfigureAwait(true);
        }

        return true;
    }, CancellationToken.None);

    public Task ResumeAsync(string? link = null) => AloneAsync(async _ =>
    {
        foreach (var chosen in Chosen(link))
        {
            chosen.IsPaused = false;
        }

        await OpenAsync().ConfigureAwait(true);
        return true;
    }, CancellationToken.None);

    public void Synchronise()
    {
        foreach (var link in _links)
        {
            link.Signal();
        }
    }

    public void Answer(string link, DeletionAnswer answer) => Find(link)?.Answer(answer);

    public Task<bool> EndConflictAsync(string link, string path, bool keepCopy) =>
        AloneAsync(_ => Find(link)?.EndConflictAsync(path, keepCopy) ?? Task.FromResult(false), CancellationToken.None);

    public Task TakeFolderBackAsync(string link) => AloneAsync(_ => Find(link)?.TakeFolderBackAsync() ?? Task.FromResult(false), CancellationToken.None);

    public Task<IReadOnlyList<string>> EndConflictsAsync(string link, IReadOnlyList<string> paths, ConflictChoice choice, IReadOnlyDictionary<string, string>? seen = null) => choice == ConflictChoice.Both
        ? KeepBothAsync(link, paths)
        : AloneAsync(_ => Find(link)?.EndConflictsAsync(paths, choice == ConflictChoice.Copy, seen) ?? Task.FromResult(paths), CancellationToken.None);

    private async Task<IReadOnlyList<string>> KeepBothAsync(string link, IReadOnlyList<string> paths)
    {
        await IgnoreAsync(link, [.. paths.Select(IgnoredProblem.OfConflict)]).ConfigureAwait(true);
        return [];
    }

    public Task<IReadOnlyList<KnownEntry>> ListAsync(string link, string folder)
    {
        var file = Path.Combine(Places.StateFolder(link), StateFiles.Database);
        return Task.Run(() => KnownEntries.Read(file, folder), CancellationToken.None);
    }

    public Task<IReadOnlyList<KnownEntry>> BrowseAsync(string folder, Guid? share, CancellationToken cancellationToken) => Linker.BrowseAsync(MainLink, folder, share, cancellationToken);

    public Task<IReadOnlyList<RemoteShare>> ReadSharesAsync(CancellationToken cancellationToken) => Linker.ReadSharesAsync(MainLink, cancellationToken);

    // Each link leaves out what the others take, which it reads when it opens. The linker closes those that must read it again.
    public Task<LinkProblem?> AddAsync(FolderPair pair, CancellationToken cancellationToken) =>
        WithChoicesAsync(either => WhileClosedAsync([], async token => (await Linker.AddAsync(MainLink, pair, token).ConfigureAwait(true)).Problem, either), cancellationToken);

    public Task<LinkProblem?> ChangeAsync(string link, FolderPair pair, CancellationToken cancellationToken) =>
        WithChoicesAsync(either => WhileClosedAsync([link], token => Linker.ChangeAsync(link, pair, token), either), cancellationToken);

    public Task<LinkProblem?> RemoveAsync(string link) => WithChoicesAsync(either => WhileClosedAsync([link], async token =>
    {
        var (isCleared, problem) = await Linker.RemoveAsync(link, token).ConfigureAwait(true);
        return Tell(isCleared, problem);
    }, either), CancellationToken.None);

    public Task<(LinkProblem? Problem, LeftOutEntries Found)> ExcludeAsync(string link, IReadOnlyList<string> leftOut, IReadOnlyList<string> takenBack, FilterChange? filters = null, ChoicesDecision? decision = null)
    {
        return takenBack.Count > 0 || filters is { Removed.Count: > 0 } ? WithChoicesAsync(ExcludeAsync, CancellationToken.None) : ExcludeAsync(CancellationToken.None);

        Task<(LinkProblem? Problem, LeftOutEntries Found)> ExcludeAsync(CancellationToken cancellationToken) =>
            WhileClosedAsync([link], token => Linker.ExcludeAndFindAsync(link, leftOut, takenBack, filters, token, decision), cancellationToken, keepsKnown: true);
    }

    public Task IgnoreAsync(string link, IReadOnlyList<IgnoredProblem> problems) =>
        KeepIgnoredAsync(link, (name, token) => Linker.IgnoreAsync(name, problems, token));

    public Task StopIgnoringAsync() => KeepIgnoredAsync(null, (name, token) => Linker.StopIgnoringAsync(name, token));

    // The links go on: what the user is told of does not change what they do.
    private Task KeepIgnoredAsync(string? link, Func<string, CancellationToken, Task<SyncProfile?>> change) => AloneAsync(async token =>
    {
        foreach (var chosen in Chosen(link))
        {
            var kept = await change(chosen.Name, token).ConfigureAwait(true);
            chosen.Profile = chosen.Profile with { Ignored = kept?.Ignored ?? [] };
        }

        return true;
    }, CancellationToken.None);

    // The links go on: they leave it alone, on both sides. Meanwhile the user may pause them, or leave out more.
    public Task<int> TrashLeftOutAsync(string link, LeftOutEntries found, Action<int> onProgress, CancellationToken cancellationToken) =>
        WithChoicesAsync(async token =>
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            _trashing = stop;
            try
            {
                return await Linker.TrashLeftOutAsync(link, found, done => toWindow(() => onProgress(done)), stop.Token).ConfigureAwait(true);
            }
            finally
            {
                _trashing = null;
                Updated?.Invoke(this, EventArgs.Empty);
            }
        }, cancellationToken);

    public void StopTrash() => _trashing?.Cancel();

    public Task<LinkProblem?> ChangePasswordAsync(string password, CancellationToken cancellationToken) =>
        WhileClosedAsync(null, token => Linker.ChangePasswordAsync(MainLink, password, token), cancellationToken);

    public Task<LinkProblem?> MoveStateAsync(string folder, CancellationToken cancellationToken) => WithChoicesAsync(either => WhileClosedAsync(null, async token =>
    {
        try
        {
            return await StateMover.MoveAsync(Places, folder, _logger, token).ConfigureAwait(true);
        }
        finally
        {
            // Whatever happened, the links must open again where the settings now say.
            Settings = SettingsLoader.Load(usual);
        }
    }, either), cancellationToken);

    public Task ChooseLanguageAsync(string language) => KeepAsync(nameof(SyncSettings.Language), language);

    public Task<LinkProblem?> LimitDeletionsAsync(int maximum, int percent) => WhileClosedAsync<LinkProblem?>(null, async token =>
    {
        try
        {
            await UserSettings.SetAsync(usual.SettingsFile, nameof(SyncSettings.MaximumDeletions), maximum, token).ConfigureAwait(true);
            await UserSettings.SetAsync(usual.SettingsFile, nameof(SyncSettings.MaximumDeletedPercent), percent, token).ConfigureAwait(true);
            return null;
        }
        finally
        {
            Settings = SettingsLoader.Load(usual);
        }
    }, CancellationToken.None, keepsKnown: true);

    public Task UseGraphicsCardAsync(bool isUsed) => KeepAsync(nameof(SyncSettings.UseGraphicsCard), isUsed);

    public Task ShowRecentChangesAsync(bool isShown) => KeepAsync(nameof(SyncSettings.ShowRecentChanges), isShown);

    public Task<LinkProblem?> DisconnectAsync() => WithChoicesAsync(either => WhileClosedAsync(null, async token =>
    {
        var (isCleared, problem) = await Linker.DisconnectAsync(MainLink, token).ConfigureAwait(true);
        return Tell(isCleared, problem);
    }, either), CancellationToken.None);

    private Task KeepAsync(string name, JsonNode value) => AloneAsync(async token =>
    {
        await UserSettings.SetAsync(usual.SettingsFile, name, value, token).ConfigureAwait(true);
        Settings = SettingsLoader.Load(usual);
        return true;
    }, CancellationToken.None);

    /// <summary>
    /// Gives up the change under way, then closes the states. Left open, they would look like a power cut at the next start,
    /// and the files deleted since would come back. Awaited before the thread of the window ends, since a change goes on there.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_life.IsCancellationRequested)
        {
            return;
        }

        await _life.CancelAsync().ConfigureAwait(false);
        await _exchange.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        await _choices.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        await Task.WhenAll(_links.Select(link => link.CloseAsync())).ConfigureAwait(false);
        _gate.Dispose();
        _choices.Dispose();
        _exchange.Dispose();
        _life.Dispose();
    }

    private SyncLink? Find(string name) => _links.FirstOrDefault(link => string.Equals(link.Name, name, StringComparison.Ordinal));

    private IEnumerable<SyncLink> Chosen(string? name) => name is null ? _links : _links.Where(link => string.Equals(link.Name, name, StringComparison.Ordinal));

    private LinkProblem? Tell(bool isCleared, LinkProblem? problem)
    {
        if (problem is null && !isCleared)
        {
            LogPasswordLeft();
        }

        return problem;
    }

    // Called during a change, from any thread, while the links belong to the one of the window.
    private async Task ReleaseAsync(string name)
    {
        var closing = new TaskCompletionSource<Task>(TaskCreationOptions.RunContinuationsAsynchronously);
        toWindow(() => closing.SetResult(Find(name)?.CloseAsync() ?? Task.CompletedTask));
        await (await closing.Task.ConfigureAwait(false)).ConfigureAwait(false);
    }

    private async Task<T> WithChoicesAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        if (_life.IsCancellationRequested)
        {
            throw new OperationCanceledException("The application ends.");
        }

        using var either = CancellationTokenSource.CreateLinkedTokenSource(_life.Token, cancellationToken);
        var waiting = _choices.WaitAsync(either.Token);
        if (!waiting.IsCompleted)
        {
            // The window says why nothing happens.
            _waitingForTrash++;
            Updated?.Invoke(this, EventArgs.Empty);
            try
            {
                await waiting.ConfigureAwait(true);
            }
            finally
            {
                _waitingForTrash--;
            }
        }
        else
        {
            await waiting.ConfigureAwait(true);
        }

        try
        {
            return await action(either.Token).ConfigureAwait(true);
        }
        finally
        {
            _choices.Release();
        }
    }

    private async Task<T> AloneAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        if (_life.IsCancellationRequested)
        {
            throw new OperationCanceledException("The application ends.");
        }

        using var either = CancellationTokenSource.CreateLinkedTokenSource(_life.Token, cancellationToken);
        await _gate.WaitAsync(either.Token).ConfigureAwait(true);
        try
        {
            return await action(either.Token).ConfigureAwait(true);
        }
        finally
        {
            _gate.Release();
            Updated?.Invoke(this, EventArgs.Empty);
        }
    }

    // Closes the named links, or all of them when names is null, for the time of a change. Those closed meanwhile open again too.
    // The other computers are told of the change, but by an exchange that makes it: failing each time, it would start itself again.
    // The places of a link stay the same with keepsKnown: what its last round told still holds, even when the change fails.
    private Task<T> WhileClosedAsync<T>(string[]? names, Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken, bool keepsKnown = false, bool exchanges = true) => AloneAsync(async token =>
    {
        var known = _links.Where(link => keepsKnown && link.Settled is not null).ToDictionary(link => link.Name, link => link.Settled, StringComparer.Ordinal);
        foreach (var link in _links.Where(link => names is null || names.Contains(link.Name, StringComparer.Ordinal)))
        {
            await link.CloseAsync().ConfigureAwait(true);
        }

        try
        {
            return await action(token).ConfigureAwait(true);
        }
        finally
        {
            // Not given up with the change: what is on the disk now is what must run.
            await ReloadAsync().ConfigureAwait(true);
            await OpenAsync().ConfigureAwait(true);
            foreach (var link in _links)
            {
                if (known.GetValueOrDefault(link.Name) is { } told)
                {
                    link.Recall(told);
                }
            }

            _ = exchanges ? ExchangeChoicesAsync() : Task.CompletedTask;
        }
    }, cancellationToken);

    private async Task ReloadAsync()
    {
        try
        {
            await LoadAsync(CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // The links known before still open, and what the change answered is still told.
            LogUnreadable(exception);
        }
    }

    // Follows the links that are on the disk. Those already there keep their state.
    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        if (await Linker.LoadAsync(MainLink, cancellationToken).ConfigureAwait(true) is not { } main)
        {
            (_links, _account) = ([], null);
            (SavedAt, IsSaved) = (null, null);
            return;
        }

        var added = (await Linker.LoadAddedAsync(MainLink, cancellationToken).ConfigureAwait(true)).OrderBy(link => link.Profile.Folder, StringComparer.CurrentCultureIgnoreCase);
        var links = new List<SyncLink>();
        foreach (var (name, profile) in main.HasFolder ? added.Prepend((MainLink, main)) : added)
        {
            var link = Find(name) ?? new SyncLink(name, profile, toWindow, () => Updated?.Invoke(this, EventArgs.Empty), _logger);
            if (!link.IsOpen)
            {
                // The round of an open link tells its own changes, which may be newer than what was read.
                link.Profile = profile;
            }

            links.Add(link);
        }

        // Together, once all of it was read: a computer that seems linked shows no failure of the start.
        (_links, _account) = (links, links.Count > 0 ? main : null);
    }

    private async Task OpenAsync()
    {
        foreach (var link in _links)
        {
            await link.OpenAsync(Linker, Settings, _life.Token).ConfigureAwait(true);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The links cannot be read.")]
    private partial void LogUnreadable(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The keyring does not answer: the entry named Tidhold Sync may still be in it.")]
    private partial void LogPasswordLeft();
}
