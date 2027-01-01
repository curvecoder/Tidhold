using System.Globalization;
using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;
using Tidhold.Sync.Rounds;

namespace Tidhold.Sync.Cli;

/// <summary>Runs the commands. It writes to the given output, so that the tests read what the user would.</summary>
internal sealed class SyncCommands(SyncPlaces places, SyncSettings settings, Func<Uri, HttpMessageHandler> createHandler, Func<string> askPassword, TextWriter console, TimeProvider clock, ILoggerFactory loggers)
{
    private readonly ProfileLinker _linker = new(places, settings, createHandler, loggers);

    // The rounds of several folders tell what they do at the same time.
    private readonly TextWriter _output = TextWriter.Synchronized(console);

    private FolderCommands Folders => new(_linker, LocalNames.Of(settings), _output);

    public async Task<int> RunAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        try
        {
            return command.Verb switch
            {
                SyncVerb.Connect => await ConnectAsync(command, cancellationToken).ConfigureAwait(false),
                SyncVerb.Disconnect => await DisconnectAsync(command, cancellationToken).ConfigureAwait(false),
                SyncVerb.Password => await ChangePasswordAsync(command, cancellationToken).ConfigureAwait(false),
                SyncVerb.Run => await SynchroniseAsync(command, cancellationToken).ConfigureAwait(false),
                _ => await Folders.RunAsync(command, cancellationToken).ConfigureAwait(false) is { } problem ? await FailAsync(problem).ConfigureAwait(false) : 0,
            };
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception))
        {
            await _output.WriteLineAsync(PlainText.Of(exception.Message)).ConfigureAwait(false);
            return 1;
        }
    }

    private async Task<int> ConnectAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        var (link, problem) = await _linker.ConnectAsync(command.Profile, command.Server, command.UserName, command.Folder, askPassword, cancellationToken, command.RemoteFolder ?? string.Empty, command.First).ConfigureAwait(false);
        if (link is null)
        {
            return await FailAsync(problem).ConfigureAwait(false);
        }

        await _output.WriteLineAsync($"{link.Profile.Folder} is linked to {link.Profile.UserName} on {link.Profile.Server}. Start it with: tidhold-sync run").ConfigureAwait(false);
        if (!link.IsPasswordProtected)
        {
            await _output.WriteLineAsync($"No keyring answers on this computer: the app password is in {places.StateFolder(command.Profile)}, which only your user can open.").ConfigureAwait(false);
        }

        return 0;
    }

    private async Task<int> ChangePasswordAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        if (await _linker.ChangePasswordAsync(command.Profile, askPassword(), cancellationToken).ConfigureAwait(false) is { } problem)
        {
            return await FailAsync(problem).ConfigureAwait(false);
        }

        await _output.WriteLineAsync("The new app password is kept. Start the synchronisation again if it was running.").ConfigureAwait(false);
        return 0;
    }

    private async Task<int> SynchroniseAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        var links = await Folders.FindAsync(command.Profile, command.Folder, cancellationToken).ConfigureAwait(false);
        if (links.Count == 0)
        {
            return await FailAsync(new LinkProblem(LinkProblemKind.NotLinked, command.Folder.Length > 0 ? command.Folder : command.Profile)).ConfigureAwait(false);
        }

        // The number was announced for one folder. It must not answer for another.
        if (command.Answer is not null && links.Count > 1)
        {
            await _output.WriteLineAsync("Several folders are linked: say which one with --folder.").ConfigureAwait(false);
            return 1;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // The commands printed for the user must reach this very link, also when only one of several runs.
        var hasSeveral = (await Folders.FindAsync(command.Profile, string.Empty, cancellationToken).ConfigureAwait(false)).Count > 1;
        var profile = string.Equals(command.Profile, SyncProfile.DefaultName, StringComparison.Ordinal) ? string.Empty : $" --name \"{command.Profile}\"";
        var followed = links.Select(link => new FollowedLink(link.Name, links.Count > 1 ? link.Profile.Folder : string.Empty, hasSeveral ? $"{profile} --folder \"{link.Profile.Folder}\"" : profile));
        var results = await Task.WhenAll(followed.Select(link => SynchroniseOrStopAsync(link, command, stop))).ConfigureAwait(false);
        if (!command.Once && cancellationToken.IsCancellationRequested)
        {
            await _output.WriteLineAsync("Stopped.").ConfigureAwait(false);
        }

        return results.Max();
    }

    // One folder that ends, or that does not even open, ends the program, which the system then starts again. Left alone among
    // the others, nobody would see that it does not work.
    private async Task<int> SynchroniseOrStopAsync(FollowedLink link, SyncCommandLine command, CancellationTokenSource stop)
    {
        try
        {
            return await FollowAsync(link, command, stop).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested && !command.Once)
        {
            // Another folder failed while this one was opening, and it tells why.
            return 0;
        }
        finally
        {
            if (!command.Once)
            {
                await stop.CancelAsync().ConfigureAwait(false);
            }
        }
    }

    // One folder. Its name is told with each line when there are several.
    private async Task<int> FollowAsync(FollowedLink link, SyncCommandLine command, CancellationTokenSource stop)
    {
        var last = SyncState.Starting;
        var (opened, problem) = await _linker.OpenAsync(link.Name, Report, stop.Token).ConfigureAwait(false);
        using var session = opened;
        if (session is null)
        {
            return await FailAsync(problem).ConfigureAwait(false);
        }

        if (command.Answer is { } answer)
        {
            session.Runner.Answer(answer);
        }

        using var rounds = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var telling = TellProgressAsync(session.Meter, rounds.Token);
        try
        {
            if (command.Once)
            {
                await RunOnceAsync(session.Runner, stop.Token).ConfigureAwait(false);
                return last == SyncState.UpToDate ? 0 : 1;
            }

            await RunUntilStoppedAsync(session.Runner, stop).ConfigureAwait(false);
            return 0;
        }
        finally
        {
            await rounds.CancelAsync().ConfigureAwait(false);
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
                _output.WriteLine(Describe(status, link));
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
                if (meter.WaitsUntil is { } until)
                {
                    await _output.WriteLineAsync(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{clock.GetLocalNow():yyyy-MM-dd HH:mm:ss} The server limits the requests. The synchronisation goes on by itself at {until.ToLocalTime():HH:mm:ss}.")).ConfigureAwait(false);
                }
                else if (meter.Read() is { } progress)
                {
                    await _output.WriteLineAsync(Describe(progress)).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The rounds are over, and there is nothing left to tell.
        }
    }

    private static async Task RunUntilStoppedAsync(SyncRunner runner, CancellationTokenSource stop)
    {
        try
        {
            await runner.RunAsync(stop.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The user or the system stops the program, or another folder failed. Nothing else ends it without a word.
        }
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
            await _output.WriteLineAsync("The keyring does not answer: the entry named Tidhold Sync may still be in it. Remove it there.").ConfigureAwait(false);
        }

        await _output.WriteLineAsync("The link is forgotten. The files stay where they are. Revoke the app password in Tidhold, under My account.").ConfigureAwait(false);
        return 0;
    }

    private string Describe(SyncProgress progress)
    {
        const double Megabyte = 1024 * 1024;
        var left = progress.Remaining is { } remaining ? string.Create(CultureInfo.InvariantCulture, $", {Math.Ceiling(remaining.TotalMinutes)} min left") : string.Empty;
        var compared = progress.ComparedTotal > 0 ? string.Create(CultureInfo.InvariantCulture, $"{progress.ComparedDone} of {progress.ComparedTotal} files compared, ") : string.Empty;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{clock.GetLocalNow():yyyy-MM-dd HH:mm:ss} {compared}{progress.FilesDone} of {progress.FilesTotal} files copied, {progress.BytesDone / Megabyte:F1} of {progress.BytesTotal / Megabyte:F1} MB{left}. {PlainText.Of(progress.Path)}");
    }

    private string Describe(SyncStatus status, FollowedLink link)
    {
        var time = clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        string[] lines = status.State switch
        {
            SyncState.UpToDate => ["Up to date."],
            SyncState.HasProblems => ["Up to date, except for: " + string.Join(" ", status.Problems.Select(problem => $"{problem.Path} ({problem.Reason})"))],
            SyncState.SignInRefused => ["The app password is refused. Create another one in Tidhold, then give it with: tidhold-sync password"],
            SyncState.NeedsAgreement => Describe(status, status.Pending, $"tidhold-sync run --once{link.Options}"),
            _ => [status.Reason ?? "The server does not answer."],
        };

        // File names and the words of a server go to a terminal, which obeys some characters. Line by line, or the ends of the
        // lines would be taken for some of them.
        var folder = link.Folder.Length > 0 ? $"{link.Folder}: " : string.Empty;
        return $"{time} {PlainText.Of(folder)}{string.Join(Environment.NewLine, lines.Select(PlainText.Of))}";
    }

    private static string Describe(LostSide side)
    {
        var left = side.Places - side.First.Count;
        var others = left > 0 ? string.Create(CultureInfo.InvariantCulture, $" and {left} more") : string.Empty;
        var place = side.IsTidhold ? "gone from Tidhold and still on this computer" : "gone from this computer and still in Tidhold";
        return string.Create(CultureInfo.InvariantCulture, $"{side.Count} files or folders are {place}: {string.Join(", ", side.First)}{others}.");
    }

    // The three answers of the window, each with its command.
    private static string[] Describe(SyncStatus status, PendingDeletions? pending, string command)
    {
        var count = status.Deletions.ToString(CultureInfo.InvariantCulture);
        var named = pending?.TakeFirstPlaces() ?? [];
        var left = (pending?.Places.Count ?? 0) - named.Count;
        var others = left > 0 ? string.Create(CultureInfo.InvariantCulture, $" and {left} more") : string.Empty;
        List<string> lines =
        [
            .. (pending?.ReadSides() ?? []).Select(Describe),
            $"{count} files or folders wait for your answer. Nothing was changed.",
            $"To delete them on the other side too: {command} --agree-to-deletions {count}",
            $"To send or download them again: {command} --put-back {count}",
        ];
        if (pending is { IsProtected: true })
        {
            // Tidhold keeps the files of a protected folder: deleting them there is no answer.
            lines =
            [
                $"{count} files of protected folders were changed or deleted on this computer: {string.Join(", ", named)}{others}. A program may be doing it. Nothing was changed.",
                $"To put the versions of Tidhold back: {command} --put-back {count} --protected",
            ];
        }

        if (pending is { Kind: PendingKind.OnlyHere })
        {
            lines =
            [
                $"{count} files are only on this computer: {string.Join(", ", named)}{others}. Nothing was copied.",
                $"To put them in the trash of this computer: {command} --agree-to-deletions {count} --only-here",
                $"To send them to Tidhold: {command} --put-back {count} --only-here",
            ];
        }

        if (pending is { CanLeaveOut: true })
        {
            lines.Add($"To leave them as they are, without synchronising them: {command} --keep-unsynchronised {count}{MarkOf(pending.Kind)}");
        }

        return [.. lines];
    }

    private static string MarkOf(PendingKind kind) => kind switch
    {
        PendingKind.Protected => " --protected",
        PendingKind.OnlyHere => " --only-here",
        _ => string.Empty,
    };

    private async Task<int> FailAsync(LinkProblem? problem)
    {
        await _output.WriteLineAsync(problem?.Message ?? string.Empty).ConfigureAwait(false);
        return 1;
    }

    // One link that runs: its folder when several are told apart, and the options that name it in a command.
    private sealed record FollowedLink(string Name, string Folder, string Options);
}
