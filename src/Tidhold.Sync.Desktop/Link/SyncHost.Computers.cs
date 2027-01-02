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
        string server, string userName, string password, IReadOnlyList<SavedFolder> folders, SavedSettings? settings, CancellationToken cancellationToken, IReadOnlyList<SavedFolder>? leftAside = null) =>
        WithChoicesAsync(either => WhileClosedAsync([], async token =>
        {
            (LinkProblem? Problem, IReadOnlyList<NotRestored> Left) restored = (null, []);
            Exception? notWritten = null;
            try
            {
                restored = await Linker.RestoreAsync(MainLink, server, userName, password, folders, token, leftAside).ConfigureAwait(true);
            }
            finally
            {
                // Also once given up: a folder that is linked by now must not run without the limits the user was shown.
                if (settings is not null && restored.Problem is null && await Linker.LoadAsync(MainLink, CancellationToken.None).ConfigureAwait(true) is not null)
                {
                    notWritten = await TakeSettingsAsync(settings).ConfigureAwait(true);
                }
            }

            return notWritten is null ? restored : (null, [.. restored.Left, new NotRestored(usual.SettingsFile, null, notWritten)]);
        }, either), cancellationToken);

    public async Task KeepComputerAsync(bool isKept)
    {
        await KeepAsync(nameof(SyncSettings.KeepComputerInTidhold), isKept).ConfigureAwait(true);
        _ = ExchangeChoicesAsync();
    }

    // The folders are linked already, and a file of settings that cannot be written must not undo them.
    private async Task<Exception?> TakeSettingsAsync(SavedSettings settings)
    {
        try
        {
            await UserSettings.SetAsync(usual.SettingsFile, settings.ReadUsable(), CancellationToken.None).ConfigureAwait(true);
            Settings = SettingsLoader.Load(usual);
            return null;
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            LogSettingsNotTaken(exception);
            return exception;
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
                var isSaved = await Linker.SaveComputerAsync(known.Account, known.Content, _life.Token).ConfigureAwait(true);
                if (!await IsStillLinkedAsync(known.Account).ConfigureAwait(true))
                {
                    return;
                }

                IsSaved = isSaved;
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

    // The user may have disconnected meanwhile, or signed in to another account, whose backup this one says nothing about.
    // Switched off before that, the backup would stay, since nothing here knows its account any more.
    private async Task<bool> IsStillLinkedAsync(KnownAccount account)
    {
        var now = await AloneAsync(token => Linker.LoadAsync(MainLink, token), _life.Token).ConfigureAwait(true);
        if (now?.ComputerId == account.Profile.ComputerId)
        {
            return true;
        }

        if (!Settings.KeepComputerInTidhold)
        {
            await Linker.ForgetThisComputerAsync(account, _life.Token).ConfigureAwait(true);
        }

        return false;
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
