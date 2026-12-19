using Microsoft.Extensions.Options;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Security;

internal static class SecurityLogRegistration
{
    public static IServiceCollection AddTidholdSecurityLog(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SecurityLogOptions>()
            .Bind(configuration.GetSection(SecurityLogOptions.SectionName))
            .PostConfigure<IOptions<StorageOptions>>((log, storage) =>
            {
                if (string.IsNullOrWhiteSpace(log.LogFile))
                {
                    log.LogFile = Path.Combine(storage.Value.DataDirectory, "logs", "security.log");
                }
            });
        services.AddSingleton<ISecurityEventLog, FileSecurityEventLog>();

        return services;
    }
}
