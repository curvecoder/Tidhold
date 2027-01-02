using Microsoft.Extensions.Logging;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Desktop.Link;

/// <summary>What Tidhold keeps of the computers of the account (ADR 0082).</summary>
internal sealed partial class SyncHost
{
    public DateTimeOffset? SavedAt { get; private set; }

    public bool? IsSaved { get; private set; }

    public Task<(IReadOnlyList<SavedComputer>? Computers, LinkProblem? Problem)> ReadComputersAsync(string server, string userName, string password, CancellationToken cancellationToken) =>
        Linker.ReadComputersAsync(server, userName, password, cancellationToken);

    public Task ForgetComputerAsync(string server, string userName, string password, Guid id, CancellationToken cancellationToken) =>
        Linker.ForgetComputerAsync(server, userName, password, id, cancellationToken);

    public Task<(LinkProblem? Problem, IReadOnlyList<NotRestored> Left)> RestoreAsync(
        string server, string userName, string password, IReadOnlyList<SavedFolder> folders, SavedSettings? settings, CancellationToken cancellationToken) =>
        WithChoicesAsync(either => WhileClosedAsync([], async token =>
        {
            var restored = await Linker.RestoreAsync(MainLink, server, userName, password, folders, token).ConfigureAwait(true);
            if (settings is not null && restored.Problem is null && restored.Left.Count < folders.Count)
            {
                await TakeSettingsAsync(settings, token).ConfigureAwait(true);
            }

            return restored;
        }, either), cancellationToken);

    public async Task KeepComputerAsync(bool isKept)
    {
        await KeepAsync(nameof(SyncSettings.KeepComputerInTidhold), isKept).ConfigureAwait(true);
        _ = ExchangeChoicesAsync();
    }

    // The folders are linked already, and a file of settings that cannot be written must not undo them.
    private async Task TakeSettingsAsync(SavedSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            foreach (var (name, value) in settings.ReadUsable())
            {
                await UserSettings.SetAsync(usual.SettingsFile, name, value, cancellationToken).ConfigureAwait(true);
            }

            Settings = SettingsLoader.Load(usual);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            LogSettingsNotTaken(exception);
        }
    }

    // After the exclusions, which it also holds. Paused by the user, the application tells nothing, but still takes back what
    // the user no longer wants there. The requests are made while the window stays usable.
    private async Task SaveComputerAsync()
    {
        try
        {
            if (!Settings.KeepComputerInTidhold)
            {
                await ForgetThisComputerAsync().ConfigureAwait(true);
            }
            else if (_links.Any(link => !link.IsPaused) && await AloneAsync(token => Linker.ReadForSavingAsync(MainLink, token), _life.Token).ConfigureAwait(true) is { } known)
            {
                IsSaved = await Linker.SaveComputerAsync(known.Account, known.Content, _life.Token).ConfigureAwait(true);
                SavedAt = IsSaved == true ? TimeProvider.System.GetUtcNow() : SavedAt;
            }
        }
        catch (OperationCanceledException) when (_life.IsCancellationRequested)
        {
            // The application ends, and the next start saves it.
            return;
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            // Offline, for instance. The settings tell it, and the next exchange tries again.
            LogNotSaved(exception);
            IsSaved = false;
        }

        toWindow(() => Updated?.Invoke(this, EventArgs.Empty));
    }

    private async Task ForgetThisComputerAsync()
    {
        if (await AloneAsync(token => Linker.ReadForForgettingAsync(MainLink, token), _life.Token).ConfigureAwait(true) is { } account)
        {
            await Linker.ForgetThisComputerAsync(account, _life.Token).ConfigureAwait(true);
            await AloneAsync(token => Linker.NoteForgottenAsync(MainLink, account, token), _life.Token).ConfigureAwait(true);
        }

        (SavedAt, IsSaved) = (null, null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Tidhold could not keep, or forget, the folders and settings of this computer.")]
    private partial void LogNotSaved(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The folders are linked, but the settings could not be written.")]
    private partial void LogSettingsNotTaken(Exception exception);
}
