using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Files;

/// <summary>
/// Composes once the names an earlier version stored as sent. Versions before 0.11 ran in invariant globalization mode,
/// where <see cref="string.Normalize(NormalizationForm)"/> returns non-ASCII text unchanged, so a name written decomposed
/// (macOS sends é as e and an accent) kept that form on disk and in the rows that name it. The server now asks only for
/// composed names, which would no longer find those files.
/// </summary>
internal sealed partial class ComposedNamesUpgrade(
    TidholdDbContext database,
    IOptions<StorageOptions> storage,
    ILogger<ComposedNamesUpgrade> logger)
{
    // Written in the data folder once the walk ends, so later starts skip it: a server holds many files.
    internal const string DoneMarker = ".names-composed";

    /// <summary>Renames the decomposed names of every home and the rows that name them. Call it at start, before any request.</summary>
    /// <returns>Whether the walk ran, false when an earlier start already did it.</returns>
    public async Task<bool> ComposeOnceAsync(CancellationToken cancellationToken)
    {
        var marker = Path.Combine(storage.Value.DataDirectory, DoneMarker);
        if (File.Exists(marker))
        {
            return false;
        }

        var locations = await database.StorageLocations.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var homes = await database.UserHomes.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var kept = new Dictionary<Guid, List<string>>();
        var isComplete = true;
        foreach (var home in homes)
        {
            var location = locations.Find(entry => entry.Id == home.LocationId);
            if (location is null || !StorageLocationCatalog.IsAvailable(location))
            {
                // Its files keep their names until the disk is back, and so do the rows: the next start tries again.
                isComplete = false;
                continue;
            }

            kept[home.UserId] = ComposeTree(Path.Combine(location.RootPath, home.Folder), string.Empty);
        }

        await ComposeRowsAsync(kept, cancellationToken).ConfigureAwait(false);
        if (isComplete)
        {
            await File.WriteAllTextAsync(marker, string.Empty, cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    /// <summary>Composes the names below <paramref name="folder"/> and returns the relative paths left decomposed.</summary>
    private List<string> ComposeTree(string folder, string relative)
    {
        var kept = new List<string>();
        if (!Directory.Exists(folder))
        {
            return kept;
        }

        foreach (var entry in Directory.EnumerateFileSystemEntries(folder).ToList())
        {
            var name = Path.GetFileName(entry);
            var composed = name.Normalize(NormalizationForm.FormC);
            var path = entry;
            if (!string.Equals(name, composed, StringComparison.Ordinal))
            {
                var target = Path.Combine(folder, composed);
                if (Path.Exists(target))
                {
                    LogNameKept(entry);
                    kept.Add(Join(relative, name));
                    continue;
                }

                Move(entry, target);
                path = target;
            }

            // A link would lead out of the home, or back above it without end.
            if (Directory.Exists(path) && new DirectoryInfo(path).LinkTarget is null)
            {
                kept.AddRange(ComposeTree(path, Join(relative, composed)));
            }
        }

        return kept;
    }

    private async Task ComposeRowsAsync(Dictionary<Guid, List<string>> kept, CancellationToken cancellationToken)
    {
        foreach (var share in await database.Shares.ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            share.Path = Compose(share.Path, kept, share.OwnerId);
        }

        foreach (var link in await database.PublicLinks.ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            link.Path = Compose(link.Path, kept, link.OwnerId);
        }

        foreach (var version in await database.FileVersions.ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            version.Path = Compose(version.Path, kept, version.OwnerId);
        }

        foreach (var password in await database.AppPasswords.Where(entry => entry.Folder != null).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            password.Folder = Compose(password.Folder ?? string.Empty, kept, password.UserId);
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Trash rows are written once and never changed by the model, so they are updated in place.
        var trash = await database.TrashItems.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var item in trash.Where(item => kept.ContainsKey(item.OwnerId) && (!IsComposed(item.Path) || !IsComposed(item.Name))))
        {
            var path = Compose(item.Path, kept, item.OwnerId);
            var name = item.Name.Normalize(NormalizationForm.FormC);
            await database.TrashItems.Where(entry => entry.Id == item.Id)
                .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.Path, path).SetProperty(entry => entry.Name, name), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // A row whose file kept its decomposed name, because the composed one was taken, still names that file.
    private static string Compose(string path, Dictionary<Guid, List<string>> kept, Guid ownerId)
    {
        if (IsComposed(path) || !kept.TryGetValue(ownerId, out var left))
        {
            return path;
        }

        return left.Exists(entry => string.Equals(path, entry, StringComparison.Ordinal) || path.StartsWith(entry + "/", StringComparison.Ordinal))
            ? path
            : path.Normalize(NormalizationForm.FormC);
    }

    private static bool IsComposed(string text) => text.IsNormalized(NormalizationForm.FormC);

    private static string Join(string relative, string name) => relative.Length == 0 ? name : relative + "/" + name;

    private static void Move(string source, string target)
    {
        if (Directory.Exists(source))
        {
            Directory.Move(source, target);
            return;
        }

        File.Move(source, target);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Kept the name of {Path}: its composed form is already taken. Rename one of them to reach it.")]
    private partial void LogNameKept(string path);
}

/// <summary>Runs <see cref="ComposedNamesUpgrade"/> at start, after the database migrations and before any request.</summary>
internal sealed class ComposedNamesStartup(IServiceScopeFactory scopes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await scope.ServiceProvider.GetRequiredService<ComposedNamesUpgrade>().ComposeOnceAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
