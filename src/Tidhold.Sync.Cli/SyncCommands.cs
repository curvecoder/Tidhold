using System.Globalization;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Cli;

/// <summary>Runs the commands. It writes to the given output, so that the tests read what the user would.</summary>
internal sealed class SyncCommands(SyncPlaces places, SyncSettings settings, Func<Uri, HttpMessageHandler> createHandler, Func<string> askPassword, TextWriter output, ILoggerFactory loggers)
{
    private readonly ProfileLinker _linker = new(places, settings, createHandler, loggers);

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
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            await output.WriteLineAsync(PlainText.Of(exception.Message)).ConfigureAwait(false);
            return 1;
        }
    }

    private async Task<int> ConnectAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        var (link, problem) = await _linker.ConnectAsync(command.Profile, command.Server, command.UserName, command.Folder, askPassword, cancellationToken).ConfigureAwait(false);
        if (link is null)
        {
            return await FailAsync(problem).ConfigureAwait(false);
        }

        await output.WriteLineAsync($"{link.Profile.Folder} is linked to {link.Profile.UserName} on {link.Profile.Server}. Start it with: tidhold-sync run").ConfigureAwait(false);
        if (!link.IsPasswordProtected)
        {
            await output.WriteLineAsync($"No keyring answers on this computer: the app password is in {places.StateFolder(command.Profile)}, which only your user can open.").ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> SynchroniseAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        var last = SyncState.Starting;
        var (opened, problem) = await _linker.OpenAsync(command.Profile, Report, cancellationToken).ConfigureAwait(false);
        using var session = opened;
        if (session is null)
        {
            return await FailAsync(problem).ConfigureAwait(false);
        }

        session.Runner.AgreeToDeletions(command.AgreedDeletions);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var telling = TellProgressAsync(session.Meter, stop.Token);
        try
        {
            if (!command.Once)
            {
                return await RunUntilStoppedAsync(session.Runner, cancellationToken).ConfigureAwait(false);
            }

            await RunOnceAsync(session.Runner, cancellationToken).ConfigureAwait(false);
            return last == SyncState.UpToDate ? 0 : 1;
        }
        finally
        {
            await stop.CancelAsync().ConfigureAwait(false);
            await telling.ConfigureAwait(false);
        }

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

    // A conflict or a file that changed asks for another round. A few are enough for a script to end.
    private async Task RunOnceAsync(SyncRunner runner, CancellationToken cancellationToken)
    {
        var again = true;
        for (var number = 0; again && number < SyncRunner.MaximumFollowingRounds; number++)
        {
            (_, again) = await runner.RunOnceAsync(cancellationToken).ConfigureAwait(false);
            await Task.Delay(again ? settings.SettleTime : TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task TellProgressAsync(SyncMeter meter, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(settings.ProgressInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                if (meter.Read() is { } progress)
                {
                    await output.WriteLineAsync(Describe(progress)).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The rounds are over, and there is nothing left to tell.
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
        var (isCleared, problem) = await _linker.DisconnectAsync(command.Profile, cancellationToken).ConfigureAwait(false);
        if (problem is not null)
        {
            return await FailAsync(problem).ConfigureAwait(false);
        }

        if (!isCleared)
        {
            await output.WriteLineAsync("The keyring does not answer: the entry named Tidhold Sync may still be in it. Remove it there.").ConfigureAwait(false);
        }

        await output.WriteLineAsync("The link is forgotten. The files stay where they are. Revoke the app password in Tidhold, under My account.").ConfigureAwait(false);
        return 0;
    }

    private static string Describe(SyncProgress progress)
    {
        const double Megabyte = 1024 * 1024;
        var left = progress.Remaining is { } remaining ? string.Create(CultureInfo.InvariantCulture, $", {Math.Ceiling(remaining.TotalMinutes)} min left") : string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss} {progress.FilesDone} of {progress.FilesTotal} files, {progress.BytesDone / Megabyte:F1} of {progress.BytesTotal / Megabyte:F1} MB{left}. {PlainText.Of(progress.Path)}");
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
        return $"{time} {PlainText.Of(text)}";
    }

    private async Task<int> FailAsync(LinkProblem? problem)
    {
        await output.WriteLineAsync(problem?.Message ?? string.Empty).ConfigureAwait(false);
        return 1;
    }
}
