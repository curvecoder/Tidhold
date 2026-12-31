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

    public Task<IReadOnlyList<ComputerChoices>> ReadChoicesAsync(string remoteFolder, Guid? share, CancellationToken cancellationToken) =>
        Linker.ReadChoicesAsync(MainLink, remoteFolder, share, cancellationToken);

    public async Task KeepChoicesAsync(string link, DateTimeOffset seenAt, bool? hasSame)
    {
        await AloneAsync(async token =>
        {
            if (Find(link) is { } chosen && await Linker.KeepChoicesAsync(link, seenAt, hasSame, token).ConfigureAwait(true) is { } kept)
            {
                chosen.Profile = WithChoicesOf(chosen.Profile, kept);
                chosen.Offers = [.. chosen.Offers.Where(offer => offer.ChangedAt > kept.ChoicesSeenAt && !kept.HasSameChoices)];
            }

            return true;
        }, CancellationToken.None).ConfigureAwait(true);
        _ = ExchangeChoicesAsync();
    }

    // Before the link opens for the first time: nothing of it was compared yet.
    private async Task<LinkProblem?> TakeChoicesAsync(IReadOnlyList<ComputerChoices> taken, CancellationToken cancellationToken)
    {
        if (taken.Count == 0)
        {
            return null;
        }

        await Linker.KeepChoicesAsync(MainLink, taken.Max(choices => choices.ChangedAt), hasSame: null, cancellationToken).ConfigureAwait(true);
        var filters = new FilterChange([.. taken.SelectMany(choices => choices.Filters).Distinct()], []);
        return await Linker.ExcludeAsync(MainLink, [.. taken.SelectMany(choices => choices.Excluded).Distinct(StringComparer.OrdinalIgnoreCase)], [], cancellationToken, filters).ConfigureAwait(true);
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
            if (await AloneAsync(token => Linker.ReadForChoicesAsync(name, token), _life.Token).ConfigureAwait(true) is not { } own)
            {
                return;
            }

            var (step, shared) = await Linker.ExchangeChoicesAsync(name, own, _life.Token).ConfigureAwait(true);
            if (step.Follow is { } follow)
            {
                // The change asks for another exchange, which tells the others that this computer has the same.
                await FollowAsync(own, name, follow).ConfigureAwait(true);
                return;
            }

            if (shared is not null && await AloneAsync(token => Linker.NoteSharedAsync(name, own, shared, token), _life.Token).ConfigureAwait(true) && Find(name) is { } link)
            {
                link.Profile = link.Profile with { ChoicesId = own.ChoicesId, Shared = shared };
                link.Offers = step.Offers;
                Updated?.Invoke(this, EventArgs.Empty);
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

    private async Task FollowAsync(SyncProfile own, string name, ComputerChoices follow)
    {
        var filters = new FilterChange([.. follow.Filters.Except(own.Filters)], [.. own.Filters.Except(follow.Filters)]);
        var (problem, _) = await ExcludeAsync(
            name,
            [.. follow.Excluded.Except(own.ExcludedFolders, StringComparer.OrdinalIgnoreCase)],
            [.. own.ExcludedFolders.Except(follow.Excluded, StringComparer.OrdinalIgnoreCase)],
            filters).ConfigureAwait(true);
        if (problem is null)
        {
            await AloneAsync(token => Linker.NoteFollowedAsync(name, follow, token), _life.Token).ConfigureAwait(true);
        }

        LogFollowed(follow.Computer, problem is null);
    }

    // A round may have left out more in the profile the window holds.
    private static SyncProfile WithChoicesOf(SyncProfile shown, SyncProfile kept) =>
        shown with { ChoicesId = kept.ChoicesId, Shared = kept.Shared, ChoicesSeenAt = kept.ChoicesSeenAt, HasSameChoices = kept.HasSameChoices };

    [LoggerMessage(Level = LogLevel.Information, Message = "What the other computers leave out could not be read.")]
    private partial void LogNotExchanged(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "The exclusions of {Computer} are taken here: {IsDone}.")]
    private partial void LogFollowed(string computer, bool isDone);
}
