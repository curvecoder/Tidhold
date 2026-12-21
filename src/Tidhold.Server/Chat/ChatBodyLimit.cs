using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Chat;

/// <summary>The body limit of the chat routes, read per request like the account routes' limit.</summary>
internal sealed class ChatBodyLimit(IServiceProvider services) : IRequestSizeLimitMetadata
{
    public long? MaxRequestBodySize => services.GetRequiredService<IOptions<ChatOptions>>().Value.RequestBodyLimit;
}
