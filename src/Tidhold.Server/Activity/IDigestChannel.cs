using Tidhold.Server.Data;

namespace Tidhold.Server.Activity;

/// <summary>A way to reach a user with their digest: e-mail or ntfy (ADR 0034).</summary>
internal interface IDigestChannel
{
    /// <summary>Name written in the journal when a send fails.</summary>
    string Name { get; }

    /// <summary>Whether the server's settings let this channel send at all.</summary>
    bool IsAvailable { get; }

    /// <summary>Where the user asked this channel to send, or null when they did not choose it.</summary>
    string? AddressOf(TidholdUser user);

    /// <summary>Sends the digest. A refusal or an unreachable server throws <see cref="Operations.NotificationException"/>.</summary>
    Task SendAsync(string address, ActivityDigest digest, CancellationToken cancellationToken);
}
