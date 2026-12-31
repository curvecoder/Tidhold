using Microsoft.Extensions.Logging;
using Tidhold.Sync.Local;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Profiles;

/// <summary>What the computers of an account tell each other of what they leave out (ADR 0080).</summary>
internal sealed partial class ProfileLinker
{
    /// <summary>The profile of a link, with the number under which it tells what it leaves out. Null when it tells nothing.</summary>
    public async Task<SyncProfile?> ReadForChoicesAsync(string name, CancellationToken cancellationToken)
    {
        var profile = await LoadAsync(name, cancellationToken).ConfigureAwait(false);
        if (profile is { ChoicesId: var id } && id == Guid.Empty)
        {
            profile = await SyncProfile.UpdateAsync(places.ProfileFile(name), known => known with { ChoicesId = Guid.NewGuid() }, cancellationToken).ConfigureAwait(false);
        }

        return profile is { HasFolder: true, Files.Count: 0 } ? profile : null;
    }

    /// <summary>
    /// Tells the server what a link leaves out, and returns what to do with what the others do. Nothing is written on the
    /// computer: the user may change or remove the link meanwhile.
    /// </summary>
    /// <param name="name">Name of the link.</param>
    /// <param name="own">Its profile.</param>
    /// <param name="note">
    /// Notes what the link has in common with the server from now on. False when the link is gone: what was told is taken back.
    /// </param>
    /// <param name="cancellationToken">Gives up the exchange.</param>
    public async Task<ChoicesStep> ExchangeChoicesAsync(string name, SyncProfile own, Func<ChoicesStep, SharedChoices, Task<bool>> note, CancellationToken cancellationToken)
    {
        if (await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return ChoicesStep.None;
        }

        using var handler = createHandler(own.Server);
        using var server = AskOnly(own, password, handler);
        if (await server.ReadChoicesAsync(own.RemoteFolder, cancellationToken).ConfigureAwait(false) is not { } known)
        {
            return ChoicesStep.None;
        }

        var step = ChoicesStep.Of(own, known);
        if (step.Follow is null && !await note(step, SharedChoices.Of(own, await server.WriteChoicesAsync(own.RemoteFolder, own, cancellationToken).ConfigureAwait(false))).ConfigureAwait(false))
        {
            // The password went with the link. This connection still has it.
            await server.ForgetChoicesAsync(own.ChoicesId, cancellationToken).ConfigureAwait(false);
        }

        return step;
    }

    /// <summary>Notes what a link has in common with the server, and returns it, or null when it was removed meanwhile.</summary>
    public async Task<SyncProfile?> NoteSharedAsync(string name, SyncProfile told, SharedChoices shared, CancellationToken cancellationToken)
    {
        // Another link may have taken the name since. One that has another folder now has nothing in common with that server's list.
        var kept = await SyncProfile.UpdateAsync(
            places.ProfileFile(name),
            profile => profile.ChoicesId == told.ChoicesId && string.Equals(profile.RemoteFolder, told.RemoteFolder, StringComparison.Ordinal) ? profile with { Shared = shared } : profile,
            cancellationToken).ConfigureAwait(false);
        return kept?.ChoicesId == told.ChoicesId ? kept : null;
    }

    /// <summary>
    /// Takes the exclusions of the other computers. The link must not be open. False when the user changed it since they were
    /// read, or when it cannot be changed now. Both the exclusions and where they come from are written at once: stopped in
    /// between, the link would tell them as a change of its own, and undo a later one.
    /// </summary>
    public async Task<bool> FollowAsync(string name, SyncProfile own, ChoicesStep step, CancellationToken cancellationToken)
    {
        if (step.Follow is not { } follow || await LoadAsync(name, cancellationToken).ConfigureAwait(false) is not { } current || !SharedChoices.IsUnchanged(own, current))
        {
            return false;
        }

        var filters = new FilterChange([.. follow.Filters.Except(current.Filters)], [.. current.Filters.Except(follow.Filters)]);
        var (problem, _, _) = await SaveChoicesAsync(
            name,
            [.. follow.Excluded.Except(current.ExcludedFolders, StringComparer.OrdinalIgnoreCase)],
            [.. current.ExcludedFolders.Except(follow.Excluded, StringComparer.OrdinalIgnoreCase)],
            filters,
            after => after with { Shared = !step.IsJoining && follow.IsSameAs(after) ? SharedChoices.Of(after, follow.ChangedAt) : new SharedChoices(string.Empty, follow.ChangedAt, IsCommon: true) },
            cancellationToken).ConfigureAwait(false);
        return problem is null;
    }

    /// <summary>What the computers of the account leave out of a folder no link of this one has yet.</summary>
    /// <param name="main">Name of the main link.</param>
    /// <param name="remoteFolder">Folder of Tidhold, or empty for all the files.</param>
    /// <param name="share">The share it is in, or null.</param>
    /// <param name="cancellationToken">Gives up the request.</param>
    public Task<IReadOnlyList<ComputerChoices>> ReadChoicesAsync(string main, string remoteFolder, Guid? share, CancellationToken cancellationToken) =>
        AskAsync(main, share, server => ReadChoicesAsync(server, remoteFolder, cancellationToken), cancellationToken);

    /// <summary>The same, before the account is linked. Nothing when the address is not valid: the link says why.</summary>
    public async Task<IReadOnlyList<ComputerChoices>> ReadChoicesAsync(string server, string userName, string password, string remoteFolder, CancellationToken cancellationToken)
    {
        if (SyncProfile.ReadServer(server).Server is not { } address || RemotePaths.Read(remoteFolder, LocalNames.Of(settings)) is not { } remote)
        {
            return [];
        }

        using var handler = createHandler(address);
        using var asked = AskOnly(new SyncProfile(address, userName, string.Empty, string.Empty), password, handler);
        return await ReadChoicesAsync(asked, remote, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Keeps what the user decided about the other computers.</summary>
    public Task<SyncProfile?> KeepChoicesAsync(string name, ChoicesDecision decision, CancellationToken cancellationToken) =>
        SyncProfile.UpdateAsync(places.ProfileFile(name), decision.Apply, cancellationToken);

    private static async Task<IReadOnlyList<ComputerChoices>> ReadChoicesAsync(HttpSyncServer server, string remoteFolder, CancellationToken cancellationToken) =>
        [.. (await server.ReadChoicesAsync(remoteFolder, cancellationToken).ConfigureAwait(false) ?? []).Where(choices => !choices.IsEmpty)];

    // Without the server, the link is removed all the same: what it told is deleted there after a time.
    private async Task ForgetChoicesAsync(string name, SyncProfile? profile, CancellationToken cancellationToken)
    {
        if (profile is not { HasFolder: true } || profile.ChoicesId == Guid.Empty || await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(settings.RetryDelay);
        try
        {
            using var handler = createHandler(profile.Server);
            using var server = AskOnly(profile, password, handler);
            await server.ForgetChoicesAsync(profile.ChoicesId, limit.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (ExpectedFailure.Is(exception) || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogChoicesLeft(loggers.CreateLogger<ProfileLinker>(), exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The server still holds what a removed link left out. It forgets it after a time.")]
    private static partial void LogChoicesLeft(ILogger logger, Exception exception);
}
