using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>What the computers of the account tell each other of what they leave out (ADR 0080).</summary>
internal sealed partial class SyncHost
{
    // One exchange at a time. Always taken before the choices and the gate, which an exchange may need.
    private readonly SemaphoreSlim _exchange = new(1, 1);

    public Task<IReadOnlyList<ComputerChoices>> ReadChoicesAsync(string server, string userName, string password, string remoteFolder, CancellationToken cancellationToken) =>
        Linker.ReadChoicesAsync(server, userName, password, remoteFolder, cancellationToken);

    public Task<IReadOnlyList<ComputerChoices>?> ReadChoicesAsync(string remoteFolder, Guid? share, CancellationToken cancellationToken) =>
        Linker.ReadChoicesAsync(MainLink, remoteFolder, share, cancellationToken);

    public async Task KeepChoicesAsync(string link, DateTimeOffset seenAt, bool? hasSame)
    {
        await AloneAsync(async token =>
        {
            if (Find(link) is { } chosen && await Linker.KeepChoicesAsync(link, new ChoicesDecision(seenAt, hasSame), token).ConfigureAwait(true) is { } kept)
            {
                chosen.Profile = WithChoicesOf(chosen.Profile, kept);
                chosen.Offers = [.. chosen.Offers.Where(offer => offer.ChangedAt > kept.ChoicesSeenAt && !kept.HasSameChoices)];
            }

            return true;
        }, CancellationToken.None).ConfigureAwait(true);
        _ = ExchangeChoicesAsync();
    }

    private async Task RepeatExchangesAsync()
    {
        while (!_life.IsCancellationRequested)
        {
            await ExchangeChoicesAsync().ConfigureAwait(true);
            await Task.Delay(Settings.ChoicesInterval, _life.Token).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task ExchangeChoicesAsync()
    {
        try
        {
            await _exchange.WaitAsync(_life.Token).ConfigureAwait(true);
        }
        catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
        {
            // The application ends, and the next start tells them.
            return;
        }

        try
        {
            foreach (var name in _links.Where(link => !link.IsPaused).Select(link => link.Name).ToList())
            {
                await ExchangeChoicesAsync(name).ConfigureAwait(true);
            }

            await SaveComputerAsync().ConfigureAwait(true);
        }
        finally
        {
            _exchange.Release();
        }
    }

    private async Task ExchangeChoicesAsync(string name)
    {
        try
        {
            // The profile is only read and written alone: written while the user removes the link, it would come back.
            if (await AloneAsync(token => IsRunning(name) ? Linker.ReadForChoicesAsync(name, token) : Task.FromResult<SyncProfile?>(null), _life.Token).ConfigureAwait(true) is not { } own)
            {
                return;
            }

            var step = await Linker.ExchangeChoicesAsync(name, own, (found, shared) => NoteSharedAsync(name, own, found, shared), _life.Token).ConfigureAwait(true);
            if (step.Follow is { } follow)
            {
                await FollowAsync(name, own, step, follow.Computer).ConfigureAwait(true);
            }
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested)
        {
            // The application ends, and the next start tells them.
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // Offline, for instance. The synchronisation tells it, and the next exchange tries again.
            LogNotExchanged(exception);
        }
    }

    // Paused by the user, a link does nothing at all.
    private bool IsRunning(string name) => Find(name) is { IsPaused: false };

    private Task<bool> NoteSharedAsync(string name, SyncProfile own, ChoicesStep step, SharedChoices shared)
    {
        // The exchange goes on in the background, and the links belong to the thread of the window.
        var noting = new TaskCompletionSource<Task<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);
        toWindow(() => noting.SetResult(AloneAsync(NoteAsync, _life.Token)));
        return noting.Task.Unwrap();

        async Task<bool> NoteAsync(CancellationToken cancellationToken)
        {
            if (await Linker.NoteSharedAsync(name, own, shared, cancellationToken).ConfigureAwait(true) is not { } kept)
            {
                return false;
            }

            if (Find(name) is { } link)
            {
                // The user may have looked at them, or changed the folder, while the server answered.
                var isAboutIt = !kept.HasSameChoices && string.Equals(kept.RemoteFolder, own.RemoteFolder, StringComparison.Ordinal);
                link.Profile = WithChoicesOf(link.Profile, kept);
                link.Offers = isAboutIt ? [.. step.Offers.Where(offer => offer.ChangedAt > kept.ChoicesSeenAt)] : [];
            }

            return true;
        }
    }

    private async Task FollowAsync(string name, SyncProfile own, ChoicesStep step, string computer)
    {
        var isDone = await WithChoicesAsync(
            either => WhileClosedAsync([name], async token => IsRunning(name) && await Linker.FollowAsync(name, own, step, token).ConfigureAwait(true), either, keepsKnown: true, exchanges: false),
            _life.Token).ConfigureAwait(true);
        LogFollowed(computer, isDone);
        if (isDone)
        {
            // The others learn that this computer has the same.
            _ = ExchangeChoicesAsync();
        }
    }

    // A round may have left out more in the profile the window holds.
    private static SyncProfile WithChoicesOf(SyncProfile shown, SyncProfile kept) =>
        shown with { ChoicesId = kept.ChoicesId, Shared = kept.Shared, ChoicesSeenAt = kept.ChoicesSeenAt, HasSameChoices = kept.HasSameChoices };

    [LoggerMessage(Level = LogLevel.Information, Message = "What the other computers leave out could not be read.")]
    private partial void LogNotExchanged(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The exclusions of {Computer} are taken here: {IsDone}.")]
    private partial void LogFollowed(string computer, bool isDone);
}
