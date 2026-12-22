using System.Security.Claims;

namespace Tidhold.Server.Calendars;

/// <summary>What a request of calendars and contacts names, opened for the signed-in account.</summary>
internal sealed record PimResolved(Guid UserId, PimTarget Target, OpenedCollection? Collection)
{
    /// <summary>The kind of the home or collection named. Null for the principal.</summary>
    public PimKind? Kind => Target.Kind;
}

/// <summary>
/// Opens what a request names for the account its app password signed in: never a collection of another account that was
/// not given to it, which is answered 404 as if it did not exist, so that no address tells whether it does.
/// </summary>
internal sealed class PimTargetResolver(PimAccessReader access, PimCollectionStore collections)
{
    /// <summary>The account of the request, or null when the request carries none.</summary>
    public static Guid? UserOf(HttpContext context) =>
        Guid.TryParse(context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId) ? userId : null;

    /// <summary>What the request names, opened, or null when it names nothing the account may see.</summary>
    public async Task<PimResolved?> ResolveAsync(HttpContext context, CancellationToken cancellationToken)
    {
        if (UserOf(context) is not { } userId || PimPaths.TargetOf(context) is not { } target)
        {
            return null;
        }

        if (target.CollectionId is not { } collectionId || target.Kind is not { } kind)
        {
            // The principal and the homes are the first addresses a client reads: the account gets its first calendar
            // and address book there, before the client lists them.
            await collections.EnsureDefaultsAsync(userId, cancellationToken).ConfigureAwait(false);
            return new PimResolved(userId, target, null);
        }

        var opened = await access.OpenAsync(userId, kind, collectionId, cancellationToken).ConfigureAwait(false);
        return opened is null ? null : new PimResolved(userId, target, opened);
    }
}
