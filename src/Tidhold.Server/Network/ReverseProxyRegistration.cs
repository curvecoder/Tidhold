using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace Tidhold.Server.Network;

internal static class ReverseProxyRegistration
{
    public static IServiceCollection AddTidholdReverseProxy(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ReverseProxyOptions>()
            .Bind(configuration.GetSection(ReverseProxyOptions.SectionName))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<ReverseProxyOptions>, ReverseProxyOptionsValidator>();

        services.AddOptions<ForwardedHeadersOptions>()
            .Configure<IOptions<ReverseProxyOptions>>((forwarded, proxy) =>
            {
                // With no known proxy and no known network the framework trusts every sender, so any client could
                // choose its own address. Tidhold applies no forwarded header at all until a proxy is declared.
                var anyProxyDeclared = proxy.Value.KnownProxies.Length > 0 || proxy.Value.KnownNetworks.Length > 0;
                forwarded.ForwardedHeaders = anyProxyDeclared
                    ? ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
                    : ForwardedHeaders.None;
                forwarded.ForwardLimit = Math.Max(proxy.Value.ForwardLimit, 1);

                // The framework trusts loopback by default; only the configured proxies may speak for a client (ADR 0005).
                forwarded.KnownProxies.Clear();
                forwarded.KnownIPNetworks.Clear();
                foreach (var address in proxy.Value.KnownProxies)
                {
                    if (IPAddress.TryParse(address, out var parsed))
                    {
                        forwarded.KnownProxies.Add(parsed);
                    }
                }

                foreach (var network in proxy.Value.KnownNetworks)
                {
                    if (System.Net.IPNetwork.TryParse(network, out var parsed))
                    {
                        forwarded.KnownIPNetworks.Add(parsed);
                    }
                }
            });

        services.AddSingleton<UntrustedForwardingDetector>();

        return services;
    }

    /// <summary>Applies the trusted forwarded headers, then warns once if an unknown address sends them.</summary>
    public static IApplicationBuilder UseTidholdForwardedHeaders(this IApplicationBuilder app)
    {
        app.UseForwardedHeaders();
        var detector = app.ApplicationServices.GetRequiredService<UntrustedForwardingDetector>();
        return app.Use(next => context =>
        {
            detector.Inspect(context);
            return next(context);
        });
    }
}
