namespace Tidhold.Server.Security;

internal static class SecurityLogRegistration
{
    public static IServiceCollection AddTidholdSecurityLog(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SecurityLogOptions>()
            .Bind(configuration.GetSection(SecurityLogOptions.SectionName))
            .Validate(log => log.MaximumPathLength > 0, $"The setting {SecurityLogOptions.SectionName}:MaximumPathLength must be greater than zero.")
            .Validate(log => log.EventInterval >= TimeSpan.Zero, $"The setting {SecurityLogOptions.SectionName}:EventInterval cannot be negative.")
            .Validate(log => log.TrackedClients > 0, $"The setting {SecurityLogOptions.SectionName}:TrackedClients must be greater than zero.")
            .Validate(log => log.QueueCapacity > 0, $"The setting {SecurityLogOptions.SectionName}:QueueCapacity must be greater than zero.")
            .ValidateOnStart();
        services.AddSingleton<SecurityEventThrottle>();
        services.AddSingleton<SecurityLogQueue>();
        services.AddSingleton<ISecurityEventLog, SecurityEventLog>();
        services.AddHostedService<SecurityLogWriter>();

        return services;
    }
}
