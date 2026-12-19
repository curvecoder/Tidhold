namespace Tidhold.Server.Security;

internal static class SecurityLogRegistration
{
    public static IServiceCollection AddTidholdSecurityLog(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SecurityLogOptions>()
            .Bind(configuration.GetSection(SecurityLogOptions.SectionName))
            .Validate(log => log.MaximumPathLength > 0, $"The setting {SecurityLogOptions.SectionName}:MaximumPathLength must be greater than zero.")
            .ValidateOnStart();
        services.AddSingleton<ISecurityEventLog, FileSecurityEventLog>();

        return services;
    }
}
