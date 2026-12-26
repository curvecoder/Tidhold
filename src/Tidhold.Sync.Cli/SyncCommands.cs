using System.Globalization;
using System.Text.Json;
using FileForge.IO;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Cli;

/// <summary>Runs the commands. It writes to the given output, so that the tests read what the user would.</summary>
internal sealed class SyncCommands(SyncPlaces places, SyncSettings settings, Func<Uri, HttpMessageHandler> createHandler, Func<string> askPassword, TextWriter output, ILoggerFactory loggers)
{
    public async Task<int> RunAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        try
        {
            return command.Verb switch
            {
                SyncVerb.Connect => await ConnectAsync(command, cancellationToken).ConfigureAwait(false),
                SyncVerb.Disconnect => await DisconnectAsync(command, cancellationToken).ConfigureAwait(false),
                _ => await SynchroniseAsync(command, cancellationToken).ConfigureAwait(false),
            };
        }
        catch (Exception exception) when (exception is ServerUnavailableException or SyncException or FolderUnavailableException or SecretStoreException or SqliteException or JsonException or IOException or UnauthorizedAccessException)
        {
            await output.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return 1;
        }
    }

    private async Task<int> ConnectAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        var (server, serverProblem) = SyncProfile.ReadServer(command.Server);
        var (folder, folderProblem) = SyncProfile.ReadFolder(command.Folder, places);
        if (server is null || folder is null)
        {
            return await FailAsync(serverProblem ?? folderProblem ?? string.Empty).ConfigureAwait(false);
        }

        if (await SyncProfile.FindOverlapAsync(folder, places, cancellationToken).ConfigureAwait(false) is { } other)
        {
            return await FailAsync($"{folder} shares files with {other}, which is already synchronised.").ConfigureAwait(false);
        }

        var file = places.ProfileFile(command.Profile);
        if (File.Exists(file))
        {
            return await FailAsync($"The profile {command.Profile} is already linked. Run tidhold-sync disconnect first, or give another --name.").ConfigureAwait(false);
        }

        var password = askPassword();
        var profile = new SyncProfile(server, command.UserName, folder, Environment.MachineName);
        var state = places.StateFolder(command.Profile);
        using (var session = SyncSession.Open(profile, password, state, settings, createHandler(server), _ => { }, loggers))
        {
            if (session is null)
            {
                return await FailAsync("This profile is in use.").ConfigureAwait(false);
            }

            await session.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }

        var (store, isProtected) = await PasswordStore.OpenAsync(state, command.Profile, cancellationToken).ConfigureAwait(false);
        await store.WriteSecretAsync(password, cancellationToken).ConfigureAwait(false);
        await profile.SaveAsync(file, cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync($"{folder} is linked to {command.UserName} on {server}. Start it with: tidhold-sync run").ConfigureAwait(false);
        if (!isProtected)
        {
            await output.WriteLineAsync($"No keyring answers on this computer: the app password is in {state}, which only your user can open.").ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> SynchroniseAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        if (await SyncProfile.LoadAsync(places.ProfileFile(command.Profile), cancellationToken).ConfigureAwait(false) is not { } profile)
        {
            return await FailAsync($"The profile {command.Profile} is not linked. Run tidhold-sync connect first.").ConfigureAwait(false);
        }

        var state = places.StateFolder(command.Profile);
        var (store, _) = await PasswordStore.OpenAsync(state, command.Profile, cancellationToken).ConfigureAwait(false);
        if (await store.ReadSecretAsync(cancellationToken).ConfigureAwait(false) is not { Length: > 0 } password)
        {
            return await FailAsync("The app password cannot be read. Run tidhold-sync disconnect, then connect again.").ConfigureAwait(false);
        }

        var last = SyncState.Starting;
        using var session = SyncSession.Open(profile, password, state, settings, createHandler(profile.Server), Report, loggers);
        if (session is null)
        {
            return await FailAsync("This folder is already synchronised by another program.").ConfigureAwait(false);
        }

        session.Runner.AgreeToDeletions(command.AgreedDeletions);

        if (!command.Once)
        {
            return await RunUntilStoppedAsync(session.Runner, cancellationToken).ConfigureAwait(false);
        }

        // A conflict or a file that changed asks for another round. A few are enough for a script to end.
        var again = true;
        for (var number = 0; again && number < SyncRunner.MaximumFollowingRounds; number++)
        {
            (_, again) = await session.Runner.RunOnceAsync(cancellationToken).ConfigureAwait(false);
            await Task.Delay(again ? settings.SettleTime : TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
        }

        return last == SyncState.UpToDate ? 0 : 1;

        void Report(SyncStatus status)
        {
            if (status.State == SyncState.Working)
            {
                return;
            }

            if (status.State != last || status.Problems.Count > 0)
            {
                output.WriteLine(Describe(status));
            }

            last = status.State;
        }
    }

    private async Task<int> RunUntilStoppedAsync(SyncRunner runner, CancellationToken cancellationToken)
    {
        try
        {
            await runner.RunAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The user or the system stops the program. Nothing else ends it without a word.
            await output.WriteLineAsync("Stopped.").ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> DisconnectAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        var state = places.StateFolder(command.Profile);
        var alone = SyncSession.Reserve(state);
        if (alone is null)
        {
            return await FailAsync("This folder is being synchronised. Stop the other program first.").ConfigureAwait(false);
        }

        bool isCleared;
        await using (alone.ConfigureAwait(false))
        {
            isCleared = await PasswordStore.ClearAsync(state, command.Profile, cancellationToken).ConfigureAwait(false);
            File.Delete(places.ProfileFile(command.Profile));
        }

        Directory.Delete(state, recursive: true);
        if (!isCleared)
        {
            await output.WriteLineAsync("The keyring does not answer: the entry named Tidhold Sync may still be in it. Remove it there.").ConfigureAwait(false);
        }

        await output.WriteLineAsync("The link is forgotten. The files stay where they are. Revoke the app password in Tidhold, under My account.").ConfigureAwait(false);
        return 0;
    }

    private static string Describe(SyncStatus status)
    {
        var time = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        var text = status.State switch
        {
            SyncState.UpToDate => "Up to date.",
            SyncState.HasProblems => "Up to date, except for: " + string.Join(" ", status.Problems.Select(problem => $"{problem.Path} ({problem.Reason})")),
            SyncState.SignInRefused => "The app password is refused. Create another one in Tidhold, then disconnect and connect again.",
            SyncState.NeedsAgreement => string.Create(CultureInfo.InvariantCulture, $"{status.Deletions} files would be deleted. Nothing was changed. If this is right, run tidhold-sync run --once --agree-to-deletions {status.Deletions}."),
            _ => status.Reason ?? "The server does not answer.",
        };

        // File names and the words of a server go to a terminal, which obeys some characters.
        return $"{time} {string.Concat(text.Select(letter => char.IsControl(letter) ? '?' : letter))}";
    }

    private async Task<int> FailAsync(string message)
    {
        await output.WriteLineAsync(message).ConfigureAwait(false);
        return 1;
    }
}
