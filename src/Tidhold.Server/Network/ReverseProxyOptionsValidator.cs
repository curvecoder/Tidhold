using System.Net;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Network;

internal sealed class ReverseProxyOptionsValidator : IValidateOptions<ReverseProxyOptions>
{
    public ValidateOptionsResult Validate(string? name, ReverseProxyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var failures = options.KnownProxies
            .Where(value => !IPAddress.TryParse(value, out _))
            .Select(value => $"{ReverseProxyOptions.SectionName}:KnownProxies contains '{value}', which is not an IP address.")
            .Concat(options.KnownNetworks
                .Where(value => !IPNetwork.TryParse(value, out _))
                .Select(value => $"{ReverseProxyOptions.SectionName}:KnownNetworks contains '{value}', which is not a network in CIDR notation such as 172.18.0.0/16."))
            .ToList();
        if (options.ForwardLimit < 1)
        {
            failures.Add($"{ReverseProxyOptions.SectionName}:ForwardLimit must be at least 1.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
