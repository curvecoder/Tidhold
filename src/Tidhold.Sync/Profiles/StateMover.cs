using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;

namespace Tidhold.Sync.Profiles;

/// <summary>
/// Moves the state of the links to another folder. Starting again without it would bring back the files deleted since the
/// last round, so the setting changes only once everything is copied, and the old copy goes last.
/// </summary>
internal static partial class StateMover
{
    /// <summary>Moves the state. No link may be open.</summary>
    public static async Task<LinkProblem?> MoveAsync(SyncPlaces places, string folder, ILogger logger, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder))
        {
            return new LinkProblem(LinkProblemKind.StateFolderNotValid, folder);
        }

        if (IsFixedByTheEnvironment())
        {
            return new LinkProblem(LinkProblemKind.StateFolderFixed);
        }

        var target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any())
        {
            return new LinkProblem(LinkProblemKind.StateFolderNotEmpty, target);
        }

        // Synchronised, the state would change at each round and start the next one.
        if (await SyncProfile.FindOverlapAsync(LinkResolver.Resolve(target), isForFiles: false, places, except: string.Empty, cancellationToken).ConfigureAwait(false) is { } synchronised)
        {
            return new LinkProblem(LinkProblemKind.StateFolderSynchronised, target, synchronised);
        }

        var states = Directory.Exists(places.Data) ? Directory.GetDirectories(places.Data).Where(StateFiles.IsState).ToList() : [];
        var reserved = new List<FileStream>();
        try
        {
            foreach (var state in states)
            {
                if (SyncSession.Reserve(state) is not { } alone)
                {
                    return new LinkProblem(LinkProblemKind.InUse);
                }

                reserved.Add(alone);
            }

            await CopyAsync(places, states, target, cancellationToken).ConfigureAwait(false);
            DeleteOld(states, StateFiles.Delete, logger);
        }
        finally
        {
            foreach (var alone in reserved)
            {
                await alone.DisposeAsync().ConfigureAwait(false);
            }
        }

        DeleteOld(states, StateFiles.Release, logger);
        return null;
    }

    // Copies everything, then changes the setting. Stopped before, it leaves nothing there, so that another try may follow.
    private static async Task CopyAsync(SyncPlaces places, List<string> states, string target, CancellationToken cancellationToken)
    {
        var isKept = false;
        try
        {
            PasswordStore.CreateOwnerOnlyFolder(target);
            foreach (var state in states)
            {
                var folder = Path.Combine(target, Path.GetFileName(state));
                PasswordStore.CreateOwnerOnlyFolder(folder);
                foreach (var file in StateFiles.Of(state))
                {
                    await CopyToDiskAsync(file, Path.Combine(folder, Path.GetFileName(file)), cancellationToken).ConfigureAwait(false);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            await UserSettings.SetAsync(places.SettingsFile, nameof(SyncSettings.StateFolder), target, cancellationToken).ConfigureAwait(false);
            isKept = true;
        }
        finally
        {
            foreach (var copy in isKept ? [] : states.Select(state => Path.Combine(target, Path.GetFileName(state))).Where(Directory.Exists))
            {
                StateFiles.Delete(copy);
                StateFiles.Release(copy);
            }
        }
    }

    // Written to the disk before the old state is deleted: a power cut must not take both.
    private static async Task CopyToDiskAsync(string source, string target, CancellationToken cancellationToken)
    {
        var from = File.OpenRead(source);
        await using (from.ConfigureAwait(false))
        {
            var to = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await using (to.ConfigureAwait(false))
            {
                await from.CopyToAsync(to, cancellationToken).ConfigureAwait(false);
                await Task.Run(() => to.Flush(flushToDisk: true), CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private static void DeleteOld(List<string> states, Action<string> delete, ILogger logger)
    {
        foreach (var state in states)
        {
            try
            {
                delete(state);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // An antivirus may hold a file. The state is already used from its new place, and what is left serves nobody.
                LogLeft(logger, exception, state);
            }
        }
    }

    // The environment wins over the file of the user: the state would move, and the program go on looking for it here.
    private static bool IsFixedByTheEnvironment() =>
        Environment.GetEnvironmentVariables().Keys.OfType<string>().Any(name =>
            string.Equals(name.Replace("__", ":", StringComparison.Ordinal), $"{SettingsLoader.Section}:{nameof(SyncSettings.StateFolder)}", StringComparison.OrdinalIgnoreCase));

    [LoggerMessage(Level = LogLevel.Warning, Message = "The state was moved, but its old copy in {Folder} could not be deleted.")]
    private static partial void LogLeft(ILogger logger, Exception exception, string folder);
}
