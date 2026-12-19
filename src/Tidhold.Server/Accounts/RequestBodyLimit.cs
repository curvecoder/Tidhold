using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Accounts;

/// <summary>
/// Endpoint metadata that lowers the largest request body Kestrel accepts for the account endpoints. The setting is read
/// per request rather than while the routes are mapped, so mapping never touches the settings before they are validated.
/// </summary>
internal sealed class RequestBodyLimit(IServiceProvider services) : IRequestSizeLimitMetadata
{
    public long? MaxRequestBodySize => services.GetRequiredService<IOptions<AccountOptions>>().Value.RequestBodyLimit;
}
