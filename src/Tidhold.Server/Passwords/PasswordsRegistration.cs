using Microsoft.AspNetCore.Identity;
using Tidhold.Server.Data;

namespace Tidhold.Server.Passwords;

internal static class PasswordsRegistration
{
    /// <summary>
    /// Registers the Argon2id hasher for accounts and links. Called before the accounts: Identity only adds its own hasher
    /// when none is registered yet.
    /// </summary>
    public static IServiceCollection AddTidholdPasswords(this IServiceCollection services, IConfiguration configuration)
    {
        const string section = PasswordStorageOptions.SectionName;
        services.AddOptions<PasswordStorageOptions>()
            .Bind(configuration.GetSection(section))
            .Validate(
                options => options.HashMemoryMegabytes is >= 1 and <= PasswordHashCost.MaximumMemoryMegabytes,
                $"The setting {section}:HashMemoryMegabytes must be between 1 and {PasswordHashCost.MaximumMemoryMegabytes}.")
            .Validate(
                options => options.HashIterations is >= 1 and <= PasswordHashCost.MaximumIterations,
                $"The setting {section}:HashIterations must be between 1 and {PasswordHashCost.MaximumIterations}.")
            .Validate(options => options.MaximumConcurrentHashes >= 1, $"The setting {section}:MaximumConcurrentHashes must be at least 1.")
            .Validate(options => options.MaximumHashWait > TimeSpan.Zero, $"The setting {section}:MaximumHashWait must be greater than zero.")
            .Validate(options => options.LegacyHashCheckInterval >= TimeSpan.Zero, $"The setting {section}:LegacyHashCheckInterval cannot be negative.")
            .Validate(options => options.BusyWarningInterval > TimeSpan.Zero, $"The setting {section}:BusyWarningInterval must be greater than zero.")
            .ValidateOnStart();
        services.AddSingleton<PasswordHashingGate>();
        services.AddSingleton<BusyWarningThrottle>();
        services.AddSingleton<IStoredHashCensus, StoredHashCensus>();
        services.AddSingleton<LeakedPasswordList>();
        services.AddSingleton<IPasswordHasher<TidholdUser>, Argon2idPasswordHasher<TidholdUser>>();
        services.AddSingleton<IPasswordHasher<PublicLink>, Argon2idPasswordHasher<PublicLink>>();
        services.AddExceptionHandler<PasswordHashingBusyHandler>();
        return services;
    }
}
