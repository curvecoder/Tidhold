using Tidhold.Sync.Local;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Cli;

/// <summary>The commands that add, show, change and remove linked folders (ADR 0061).</summary>
internal sealed class FolderCommands(ProfileLinker linker, LocalNames names, TextWriter output)
{
    /// <summary>The main link and those added to it, or only the one of a folder when it is given.</summary>
    public async Task<IReadOnlyList<(string Name, SyncProfile Profile)>> FindAsync(string main, string folder, CancellationToken cancellationToken)
    {
        if (await linker.LoadAsync(main, cancellationToken).ConfigureAwait(false) is not { } profile)
        {
            return [];
        }

        var all = (await linker.LoadAddedAsync(main, cancellationToken).ConfigureAwait(false)).AsEnumerable();
        all = profile.HasFolder ? all.Prepend((main, profile)) : all;
        if (folder.Length == 0)
        {
            return [.. all];
        }

        var wanted = Path.TrimEndingDirectorySeparator(LinkResolver.Resolve(Path.GetFullPath(folder)));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return [.. all.Where(link => string.Equals(link.Profile.Folder, wanted, comparison))];
    }

    public async Task<LinkProblem?> RunAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        if (command.Verb == SyncVerb.Shares)
        {
            return await ListSharesAsync(command.Profile, cancellationToken).ConfigureAwait(false);
        }

        if (command.Verb == SyncVerb.Add)
        {
            return await AddAsync(command, cancellationToken).ConfigureAwait(false);
        }

        var links = await FindAsync(command.Profile, command.Folder, cancellationToken).ConfigureAwait(false);
        if (links.Count == 0)
        {
            return new LinkProblem(LinkProblemKind.NotLinked, command.Folder.Length > 0 ? command.Folder : command.Profile);
        }

        var (name, profile) = links[0];
        switch (command.Verb)
        {
            case SyncVerb.List:
                await ListAsync(links).ConfigureAwait(false);
                return null;
            case SyncVerb.Change:
                var changed = new FolderPair(command.NewFolder, command.RemoteFolder ?? profile.RemoteFolder, profile.Files);
                return await TellAsync(await linker.ChangeAsync(name, changed, cancellationToken).ConfigureAwait(false), $"The link now goes with {command.NewFolder}.").ConfigureAwait(false);
            case SyncVerb.Remove:
                var (_, problem) = await linker.RemoveAsync(name, cancellationToken).ConfigureAwait(false);
                return await TellAsync(problem, $"{profile.Folder} is no longer synchronised. The files stay where they are.").ConfigureAwait(false);
            default:
                return await LeaveOutAsync(name, profile, command, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<LinkProblem?> AddAsync(SyncCommandLine command, CancellationToken cancellationToken)
    {
        if (command.Without.FirstOrDefault(path => RemotePaths.Read(path, names) is not { Length: > 0 }) is { } wrong)
        {
            return new LinkProblem(LinkProblemKind.RemoteFolderNotValid, wrong);
        }

        var (filters, notPattern) = ReadFilters(command);
        if (notPattern is not null)
        {
            return notPattern;
        }

        RemoteShare? share = null;
        if (command.Share.Length > 0)
        {
            share = (await linker.ReadSharesAsync(command.Profile, cancellationToken).ConfigureAwait(false)).FirstOrDefault(each => IsNamed(each, command.Share));
            if (share is null)
            {
                return new LinkProblem(LinkProblemKind.ShareNotFound, command.Share);
            }
        }

        // A file shared on its own is the only one there is.
        IReadOnlyList<string> files = share is { IsFile: true } ? [share.Name] : command.Files;
        if (files.Count > 0 && filters.Count > 0)
        {
            return new LinkProblem(LinkProblemKind.FilterNeedsFolder, filters[0].Pattern);
        }

        // Taken out of the main folder, it would otherwise send all that the main one leaves out.
        IReadOnlyList<ExclusionFilter> same = files.Count == 0 && share is null && await linker.LoadAsync(command.Profile, cancellationToken).ConfigureAwait(false) is { HasFolder: true } main ? main.ReadFiltersForAll() : [];
        var pair = new FolderPair(command.Folder, command.RemoteFolder ?? string.Empty, files)
        {
            Excluded = [.. command.Without.Select(path => RemotePaths.Read(path, names)).OfType<string>()],
            Filters = new FilterChange([.. filters.Union(same)], []),
            Share = share,
            First = command.First,
        };
        var (_, refused) = await linker.AddAsync(command.Profile, pair, cancellationToken).ConfigureAwait(false);
        var remote = command.RemoteFolder is null or "/" ? "all the files" : command.RemoteFolder;
        return await TellAsync(refused, $"{command.Folder} is now synchronised with {remote} {(share is null ? "in Tidhold" : $"of {share.Label}")}.{(same.Count > 0 ? $" As in the main folder, it leaves out {string.Join(", ", same.Select(Describe))}." : string.Empty)}").ConfigureAwait(false);
    }

    // Two shares may have the same name. Their id, which the list shows, tells them apart.
    private static bool IsNamed(RemoteShare share, string text) =>
        string.Equals(share.Label, text, StringComparison.OrdinalIgnoreCase) || (Guid.TryParse(text, out var id) && share.Id == id);

    private async Task<LinkProblem?> ListSharesAsync(string profile, CancellationToken cancellationToken)
    {
        if (await linker.LoadAsync(profile, cancellationToken).ConfigureAwait(false) is null)
        {
            return new LinkProblem(LinkProblemKind.NotLinked, profile);
        }

        var shares = await linker.ReadSharesAsync(profile, cancellationToken).ConfigureAwait(false);
        foreach (var share in shares)
        {
            await output.WriteLineAsync(PlainText.Of($"{share.Label}{(share.IsReadOnly ? ", read only" : string.Empty)} = {share.Id}")).ConfigureAwait(false);
        }

        return shares.Count > 0 ? null : await TellAsync(null, "Nothing is shared with you.").ConfigureAwait(false);
    }

    private async Task<LinkProblem?> LeaveOutAsync(string name, SyncProfile profile, SyncCommandLine command, CancellationToken cancellationToken)
    {
        if (RemotePaths.Read(command.Path, names) is not { } path || (path.Length == 0 && command.Path.Length > 0))
        {
            return new LinkProblem(LinkProblemKind.RemoteFolderNotValid, command.Path);
        }

        var (told, notPattern) = ReadFilters(command);
        if (notPattern is not null)
        {
            return notPattern;
        }

        var isLeftOut = command.Verb == SyncVerb.LeaveOut;
        if (told.FirstOrDefault(filter => profile.Files.Count > 0 || (!isLeftOut && !profile.Filters.Contains(filter))) is { } wrong)
        {
            return new LinkProblem(profile.Files.Count > 0 ? LinkProblemKind.FilterNeedsFolder : LinkProblemKind.FilterNotThere, Describe(wrong));
        }

        IReadOnlyList<string> paths = path.Length > 0 ? [path] : [];
        var filters = isLeftOut ? new FilterChange(told, []) : new FilterChange([], told);
        var (problem, found) = await linker.ExcludeAndFindAsync(name, isLeftOut ? paths : [], isLeftOut ? [] : paths, filters, cancellationToken).ConfigureAwait(false);
        var what = string.Join(", ", paths.Concat(told.Select(Describe)));
        var refused = await TellAsync(problem, isLeftOut ? $"Left out from the next start: {what}." : $"Synchronised again from the next start: {what}.").ConfigureAwait(false);
        if (refused is null && command.TrashesInTidhold)
        {
            var kept = await linker.TrashLeftOutAsync(name, found, _ => { }, cancellationToken).ConfigureAwait(false);
            await TellAsync(null, $"Files in the trash of Tidhold: {found.Files - kept}. Files that could not go there: {kept}.").ConfigureAwait(false);
        }

        return refused;
    }

    private (IReadOnlyList<ExclusionFilter> Filters, LinkProblem? Problem) ReadFilters(SyncCommandLine command)
    {
        var filters = new List<ExclusionFilter>();
        foreach (var (text, isFolder) in command.FilesLike.Select(text => (text, false)).Concat(command.FoldersLike.Select(text => (text, true))))
        {
            if (ExclusionFilter.Read(text, isFolder, names) is not { } filter)
            {
                return ([], new LinkProblem(LinkProblemKind.FilterNotValid, text));
            }

            filters.Add(filter);
        }

        return (filters, null);
    }

    private static string Describe(ExclusionFilter filter) => $"{(filter.IsFolder ? "folders" : "files")} like {filter.Pattern}";

    private async Task ListAsync(IEnumerable<(string Name, SyncProfile Profile)> links)
    {
        foreach (var (_, profile) in links)
        {
            var remote = profile.RemoteFolder.Length > 0 ? profile.RemoteFolder : "all the files";
            remote = profile.Share is null ? remote : $"{remote} of {profile.ShareLabel}";
            await output.WriteLineAsync(PlainText.Of($"{profile.Folder} = {remote}")).ConfigureAwait(false);
            foreach (var line in profile.Files.Select(file => $"  only {file}").Concat(profile.ExcludedFolders.Select(path => $"  without {path}")).Concat(profile.Filters.Select(filter => $"  without {Describe(filter)}")))
            {
                await output.WriteLineAsync(PlainText.Of(line)).ConfigureAwait(false);
            }
        }
    }

    private async Task<LinkProblem?> TellAsync(LinkProblem? problem, string done)
    {
        if (problem is null)
        {
            await output.WriteLineAsync(PlainText.Of(done)).ConfigureAwait(false);
        }

        return problem;
    }
}
