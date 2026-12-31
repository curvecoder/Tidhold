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
    /// <param name="cancellationToken">Gives up the exchange.</param>
    /// <returns>What to do, and what the link has in common with the server from now on, or null for no change.</returns>
    public async Task<(ChoicesStep Step, SharedChoices? Shared)> ExchangeChoicesAsync(string name, SyncProfile own, CancellationToken cancellationToken)
    {
        if (await ReadPasswordAsync(name, cancellationToken).ConfigureAwait(false) is not { } password)
        {
            return (ChoicesStep.None, null);
        }

        using var handler = createHandler(own.Server);
        using var server = AskOnly(own, password, handler);
        if (await server.ReadChoicesAsync(own.RemoteFolder, cancellationToken).ConfigureAwait(false) is not { } known)
        {
            return (ChoicesStep.None, null);
        }

        var step = ChoicesStep.Of(own, known);
        return (step, step.Follow is null ? SharedChoices.Of(own, await server.WriteChoicesAsync(own.RemoteFolder, own, cancellationToken).ConfigureAwait(false)) : null);
    }

    /// <summary>
    /// Notes what a link has in common with the server. False when the link was removed while it told its exclusions, which
    /// are then taken back.
    /// </summary>
    public async Task<bool> NoteSharedAsync(string name, SyncProfile told, SharedChoices shared, CancellationToken cancellationToken)
    {
        // Another link may have taken the name since.
        if (await SyncProfile.UpdateAsync(places.ProfileFile(name), profile => profile.ChoicesId == told.ChoicesId ? profile with { Shared = shared } : profile, cancellationToken).ConfigureAwait(false) is { } kept
            && kept.ChoicesId == told.ChoicesId)
        {
            return true;
        }

        await ForgetChoicesAsync(name, told, cancellationToken).ConfigureAwait(false);
        return false;
    }

    /// <summary>
    /// Notes that a link has the exclusions of another computer. Changed again by the user since, or not taken whole, they
    /// are its own: the next exchange tells them.
    /// </summary>
    public Task<SyncProfile?> NoteFollowedAsync(string name, ComputerChoices followed, CancellationToken cancellationToken) =>
        SyncProfile.UpdateAsync(
            places.ProfileFile(name),
            profile => profile with { Shared = followed.IsSameAs(profile) ? SharedChoices.Of(profile, followed.ChangedAt) : new SharedChoices(string.Empty, followed.ChangedAt, IsCommon: true) },
            cancellationToken);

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
    /// <param name="name">Name of the link.</param>
    /// <param name="seenAt">The last change the user looked at.</param>
    /// <param name="hasSame">Whether the link leaves out the same as they do, or null to leave that as it is.</param>
    /// <param name="cancellationToken">Gives up the change.</param>
    public Task<SyncProfile?> KeepChoicesAsync(string name, DateTimeOffset seenAt, bool? hasSame, CancellationToken cancellationToken) =>
        SyncProfile.UpdateAsync(
            places.ProfileFile(name),
            profile => profile with { ChoicesSeenAt = seenAt > profile.ChoicesSeenAt ? seenAt : profile.ChoicesSeenAt, HasSameChoices = hasSame ?? profile.HasSameChoices },
            cancellationToken);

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
