using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;
using Tidhold.Server.Files;

namespace Tidhold.Server.Activity;

/// <summary>
/// Filter of the upload routes, the web interface's and WebDAV's: once a file is written into a share, its owner is told
/// who added it. It runs after the upload, so a refused or failed one records nothing.
/// </summary>
internal static class ShareUploadActivity
{
    public static async ValueTask<object?> RecordAsync(EndpointFilterInvocationContext invocation, EndpointFilterDelegate next)
    {
        var result = await next(invocation).ConfigureAwait(false);
        var context = invocation.HttpContext;
        if (result is not IStatusCodeHttpResult { StatusCode: >= StatusCodes.Status200OK and < StatusCodes.Status300MultipleChoices }
            || FileRequestResolver.ShareIdOf(context) is not { } shareId)
        {
            return result;
        }

        var users = context.RequestServices.GetRequiredService<UserManager<TidholdUser>>();
        if (Guid.TryParse(users.GetUserId(context.User), out var uploaderId))
        {
            var activity = context.RequestServices.GetRequiredService<ActivityRecorder>();
            using var deadline = activity.Deadline();
            await activity.RecordShareUploadAsync(shareId, uploaderId, deadline.Token).ConfigureAwait(false);
        }

        return result;
    }
}
