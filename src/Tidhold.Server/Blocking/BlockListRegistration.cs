namespace Tidhold.Server.Blocking;

/// <summary>Settings, services and middleware of the block list.</summary>
internal static class BlockListRegistration
{
    public static IServiceCollection AddTidholdBlockList(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = BlockListOptions.SectionName;
        services.AddOptions<BlockListOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(options => options.MaximumEntries >= 1, $"The setting {section}:MaximumEntries must be at least 1.")
            .Validate(options => options.MaximumDuration > TimeSpan.Zero, $"The setting {section}:MaximumDuration must be positive.")
            .ValidateOnStart();
        services.AddSingleton<BlockList>();
        return services;
    }

    public static IApplicationBuilder UseTidholdBlockList(this IApplicationBuilder app) => app.UseMiddleware<BlockListMiddleware>();
}
