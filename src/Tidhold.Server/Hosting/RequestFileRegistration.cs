using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Tidhold.Server.Hosting;

/// <summary>The check of the request files that tidholdctl leaves for the server's start (ADR 0039, ADR 0040).</summary>
internal static class RequestFileRegistration
{
    /// <summary>Adds the check once, whichever feature asks for it first.</summary>
    public static IServiceCollection AddRequestFileAuthorCheck(this IServiceCollection services)
    {
        if (OperatingSystem.IsLinux())
        {
            services.TryAddSingleton<IRequestFileAuthorCheck, LinuxRequestFileAuthorCheck>();
        }
        else
        {
            services.TryAddSingleton<IRequestFileAuthorCheck, PortableRequestFileAuthorCheck>();
        }
        return services;
    }
}
