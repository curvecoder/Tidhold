using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Links;

/// <summary>The visitor's side of a drop link: files sent into a folder the visitor never sees (ADR 0032).</summary>
internal static class PublicLinkDrop
{
    /// <summary>Bytes the link may still receive.</summary>
    public static long RemainingBytes(PublicLink link) => Math.Max(0, (link.DropLimitBytes ?? 0) - link.DroppedBytes);

    public static async Task<IResult> ReceiveAsync(
        HttpContext context,
        string token,
        PublicLinkVisit visit,
        PublicLinkUnlock unlock,
        DropReceiver receiver,
        ActivityRecorder activity,
        FileAccessPolicy policy,
        HomeWriteLeases leases)
    {
        var (link, refusal) = await visit.OpenAsync(context, token).ConfigureAwait(false);
        if (link is null || !link.IsDrop)
        {
            return refusal ?? visit.NotFound(context);
        }

        var t = visit.TextOf(context);
        if (!PublicLinkPages.IsSameSite(context.Request))
        {
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.Message(t, t.T("This form was sent from another site"), t.T("Open the link and send the files from its page.")));
        }

        if (!unlock.IsOpen(context, link))
        {
            return visit.Page(context, StatusCodes.Status403Forbidden, PublicLinkPageRenderer.PasswordForm(t, token, t.T("Enter the password first.")));
        }

        // Held like any other write until the response ends, so that a move of the owner's home waits for the files to be
        // placed: placed while the home is copied, they would land in the old folder, which the move then sets aside.
        if (await policy.IsHomeBeingMovedAsync(link.OwnerId, context.RequestAborted).ConfigureAwait(false) || leases.TryEnter(link.OwnerId) is not { } lease)
        {
            return visit.Page(context, StatusCodes.Status423Locked, PublicLinkPageRenderer.Message(t, t.T("This folder cannot receive files right now"), t.T("Try again in a few minutes.")));
        }

        context.Response.RegisterForDispose(lease);

        // Read once the home can no longer move: read before, it could name the place the home just left.
        var (target, _) = await visit.ResolveAsync(context, link, null).ConfigureAwait(false);
        if (target is null || !Directory.Exists(target.FullPath))
        {
            return visit.NotFound(context);
        }

        var outcome = await receiver.ReceiveAsync(context, link, target).ConfigureAwait(false);
        if (outcome.Names is { } names)
        {
            using var deadline = activity.Deadline();
            await activity.RecordDropAsync(link.OwnerId, link.Path, names.Count, deadline.Token).ConfigureAwait(false);
            return visit.Page(context, StatusCodes.Status200OK, PublicLinkPageRenderer.Received(t, token, names));
        }

        if (outcome.StatusCode == StatusCodes.Status404NotFound)
        {
            return visit.NotFound(context);
        }

        var remaining = Math.Max(0, RemainingBytes(link) - outcome.CountedBytes);
        return visit.Page(context, outcome.StatusCode, PublicLinkPageRenderer.DropForm(t, token, PublicLinkPages.LinkName(link), remaining, t.T(outcome.Error ?? string.Empty)));
    }
}

/// <summary>
/// Raises the largest body Kestrel accepts on the drop route to the most a link may receive, plus the headers of each file part.
/// Read per request, so mapping the routes never reads settings before they are validated.
/// </summary>
internal sealed class DropSizeLimit(IServiceProvider services) : IRequestSizeLimitMetadata
{
    public long? MaxRequestBodySize => DropReceiver.LargestBody(services.GetRequiredService<IOptions<PublicLinksOptions>>().Value);
}
