using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Api;
using Tidhold.Server.Data;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Accounts;

internal static partial class AccountRegistration
{
    // Length of the user name column created by Identity's schema.
    private const int MaximumStoredUserNameLength = 256;

    public static IServiceCollection AddTidholdAccounts(this IServiceCollection services, IConfiguration configuration)
    {
        AddSettings(services, configuration);

        services.AddSingleton<SecondFactorSecretProtector>();
        services.AddIdentity<TidholdUser, TidholdRole>()
            .AddUserStore<ProtectedSecretsUserStore>()
            .AddEntityFrameworkStores<TidholdDbContext>()
            .AddDefaultTokenProviders()
            .AddPasswordValidator<GuessablePasswordValidator>();
        services.AddSingleton<SessionRevocations>();
        services.AddScoped<ISecurityStampValidator, AccountSessionValidator>();
        services.AddHostedService<SecretsAtRestUpgrade>();
        services.AddOptions<IdentityOptions>()
            .Configure<IOptions<AccountOptions>, IOptions<SignInProtectionOptions>>((identity, accounts, protection) =>
            {
                // Length only, without composition rules (NIST SP 800-63B): long passphrases beat complex short passwords.
                identity.Password.RequiredLength = accounts.Value.PasswordMinimumLength;
                identity.Password.RequireDigit = false;
                identity.Password.RequireLowercase = false;
                identity.Password.RequireUppercase = false;
                identity.Password.RequireNonAlphanumeric = false;
                identity.Password.RequiredUniqueChars = 1;
                identity.Lockout.AllowedForNewUsers = true;
                identity.Lockout.MaxFailedAccessAttempts = protection.Value.AccountMaxFailures;
                identity.Lockout.DefaultLockoutTimeSpan = protection.Value.AccountLockoutDuration;
            });
        ConfigureSecondFactors(services);
        ConfigureCookies(services);
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        services.AddSingleton<SetupCode>();
        services.AddSingleton<SetupCodeFile>();
        services.AddSingleton<AddressSignInGuard>();
        services.AddSingleton<DecoyPasswordHash>();
        services.AddSingleton<ClientFailureRecorder>();
        // Identity registers its normalizer per request, and the gate lives for the whole process. Tidhold keeps Identity's
        // default normalizer, so the gate uses the same one (CredentialCheckGateTests checks they agree).
        services.AddSingleton(_ => new CredentialCheckGate(new UpperInvariantLookupNormalizer()));
        services.AddSingleton<AccountInputLimits>();
        services.AddScoped<AccountLockout>();
        services.AddScoped<PasswordSignInService>();
        services.AddScoped<SecondFactorSignInService>();
        services.AddScoped<PasskeySignInService>();
        services.AddScoped<SecondFactorChangeGuard>();
        services.AddScoped<ReauthenticationService>();
        services.AddScoped<AccountLinkService>();
        services.AddScoped<AccountProfileReader>();
        services.AddHostedService<SetupCodeIssuer>();
        services.ConfigureHttpJsonOptions(json =>
        {
            // A missing or null field is a 400 at the boundary instead of a null deep inside Identity.
            json.SerializerOptions.RespectNullableAnnotations = true;
            json.SerializerOptions.RespectRequiredConstructorParameters = true;
        });

        return services;
    }

    public static IEndpointRouteBuilder MapTidholdAccounts(this IEndpointRouteBuilder endpoints)
    {
        var api = endpoints.MapGroup("/api").WithMetadata(new RequestBodyLimit(endpoints.ServiceProvider)).CookieOnly();
        api.MapAuthEndpoints();
        api.MapSetupEndpoints();
        api.MapAccountEndpoints();
        api.MapSecondFactorEndpoints();
        api.MapPasskeyEndpoints();
        api.MapAccountLinkEndpoints();

        return endpoints;
    }

    private static void AddSettings(IServiceCollection services, IConfiguration configuration)
    {
        const string accounts = AccountOptions.SectionName;
        services.AddOptions<AccountOptions>()
            .Bind(configuration.GetSection(accounts))
            .Validate(options => options.PasswordMinimumLength >= 8, $"The setting {accounts}:PasswordMinimumLength must be at least 8.")
            .Validate(
                options => options.PasswordMaximumLength >= options.PasswordMinimumLength,
                $"The setting {accounts}:PasswordMaximumLength cannot be lower than {accounts}:PasswordMinimumLength.")
            .Validate(
                options => options.UserNameMaximumLength is >= 1 and <= MaximumStoredUserNameLength,
                $"The setting {accounts}:UserNameMaximumLength must be between 1 and {MaximumStoredUserNameLength}.")
            .Validate(options => options.DisplayNameMaximumLength >= 1, $"The setting {accounts}:DisplayNameMaximumLength must be at least 1.")
            .Validate(options => !string.IsNullOrWhiteSpace(options.AuthenticatorIssuer), $"The setting {accounts}:AuthenticatorIssuer cannot be empty.")
            .Validate(options => options.RecoveryCodeCount >= 1, $"The setting {accounts}:RecoveryCodeCount must be at least 1.")
            .Validate(options => options.SecondFactorTimeout > TimeSpan.Zero, $"The setting {accounts}:SecondFactorTimeout must be greater than zero.")
            .Validate(options => options.InvitationLifetime > TimeSpan.Zero, $"The setting {accounts}:InvitationLifetime must be greater than zero.")
            .Validate(options => options.ResetLinkLifetime > TimeSpan.Zero, $"The setting {accounts}:ResetLinkLifetime must be greater than zero.")
            .Validate(options => options.RequestBodyLimit >= 1024, $"The setting {accounts}:RequestBodyLimit must be at least 1024 bytes.")
            .Validate(options => options.SessionLifetime > TimeSpan.Zero, $"The setting {accounts}:SessionLifetime must be greater than zero.")
            .Validate(options => options.SessionValidationInterval >= TimeSpan.Zero, $"The setting {accounts}:SessionValidationInterval cannot be negative.")
            .Validate(
                options => options.SessionValidationInterval <= AccountOptions.MaximumSessionValidationInterval,
                $"The setting {accounts}:SessionValidationInterval cannot be longer than 00:05:00.")
            .Validate(
                options => CookieNamePattern().IsMatch(options.CookieNamePrefix),
                $"The setting {accounts}:CookieNamePrefix must contain only letters, digits, '-' and '_'.")
            .ValidateOnStart();

        const string passkeys = PasskeyOptions.SectionName;
        services.AddOptions<PasskeyOptions>()
            .Bind(configuration.GetSection(passkeys))
            .Validate(options => options.AuthenticatorTimeout > TimeSpan.Zero, $"The setting {passkeys}:AuthenticatorTimeout must be greater than zero.")
            .Validate(options => options.NameMaximumLength >= 1, $"The setting {passkeys}:NameMaximumLength must be at least 1.")
            .Validate(options => options.MaximumPerUser >= 1, $"The setting {passkeys}:MaximumPerUser must be at least 1.")
            .ValidateOnStart();

        const string protection = SignInProtectionOptions.SectionName;
        services.AddOptions<SignInProtectionOptions>()
            .Bind(configuration.GetSection(protection))
            .Validate(options => options.AccountMaxFailures >= 1, $"The setting {protection}:AccountMaxFailures must be at least 1.")
            .Validate(options => options.AddressMaxFailures >= 1, $"The setting {protection}:AddressMaxFailures must be at least 1.")
            .Validate(options => options.AccountLockoutDuration > TimeSpan.Zero, $"The setting {protection}:AccountLockoutDuration must be greater than zero.")
            .Validate(options => options.AddressLockoutDuration > TimeSpan.Zero, $"The setting {protection}:AddressLockoutDuration must be greater than zero.")
            .Validate(
                options => options.MaximumLockoutDuration >= options.AccountLockoutDuration && options.MaximumLockoutDuration >= options.AddressLockoutDuration,
                $"The setting {protection}:MaximumLockoutDuration cannot be shorter than the first lockout durations.")
            .Validate(options => options.TrackedAddresses >= 1, $"The setting {protection}:TrackedAddresses must be at least 1.")
            .ValidateOnStart();
    }

    private static void ConfigureSecondFactors(IServiceCollection services)
    {
        services.AddOptions<IdentityPasskeyOptions>()
            .Configure<IOptions<PasskeyOptions>>((identity, passkeys) =>
            {
                identity.ServerDomain = string.IsNullOrWhiteSpace(passkeys.Value.ServerDomain) ? null : passkeys.Value.ServerDomain;
                identity.AuthenticatorTimeout = passkeys.Value.AuthenticatorTimeout;
            });
        services.AddOptions<SecurityStampValidatorOptions>()
            .Configure<IOptions<AccountOptions>>((validator, accounts) =>
            {
                validator.ValidationInterval = accounts.Value.SessionValidationInterval;

                // Identity rebuilds the session from the account at each check and drops the two-factor mark. It is carried over.
                validator.OnRefreshingPrincipal = context =>
                {
                    AccountClaims.CarryOver(context.CurrentPrincipal, context.NewPrincipal);
                    return Task.CompletedTask;
                };
            });
    }

    private static void ConfigureCookies(IServiceCollection services)
    {
        services.AddOptions<CookieAuthenticationOptions>(IdentityConstants.ApplicationScheme)
            .Configure<IOptions<AccountOptions>>((cookie, accounts) =>
            {
                cookie.Cookie.Name = $"{accounts.Value.CookieNamePrefix}-session";
                SecureCookie(cookie.Cookie);
                cookie.ExpireTimeSpan = accounts.Value.SessionLifetime;
                cookie.SlidingExpiration = true;

                // The API answers with status codes. The interface decides where to go, not a redirect to a login page.
                cookie.Events.OnRedirectToLogin = context => WriteStatus(context.Response, StatusCodes.Status401Unauthorized);
                cookie.Events.OnRedirectToAccessDenied = context => WriteStatus(context.Response, StatusCodes.Status403Forbidden);
            });
        foreach (var (scheme, suffix) in new[]
        {
            (IdentityConstants.TwoFactorUserIdScheme, "two-factor"),
            (IdentityConstants.TwoFactorRememberMeScheme, "remember-device"),
            (IdentityConstants.ExternalScheme, "external"),
        })
        {
            services.AddOptions<CookieAuthenticationOptions>(scheme)
                .Configure<IOptions<AccountOptions>>((cookie, accounts) =>
                {
                    cookie.Cookie.Name = $"{accounts.Value.CookieNamePrefix}-{suffix}";
                    SecureCookie(cookie.Cookie);
                    if (string.Equals(scheme, IdentityConstants.TwoFactorUserIdScheme, StringComparison.Ordinal))
                    {
                        cookie.ExpireTimeSpan = accounts.Value.SecondFactorTimeout;
                        cookie.Events.OnSigningIn = PendingSignInStamp.AddAsync;
                        cookie.Events.OnValidatePrincipal = PendingSignInStamp.CheckAsync;
                    }
                });
        }

        services.AddAntiforgery(_ => { });
        services.AddOptions<AntiforgeryOptions>()
            .Configure<IOptions<AccountOptions>>((antiforgery, accounts) =>
            {
                antiforgery.HeaderName = AntiforgeryHeaderCheck.HeaderName;
                antiforgery.Cookie.Name = $"{accounts.Value.CookieNamePrefix}-antiforgery";
                SecureCookie(antiforgery.Cookie);
                antiforgery.SuppressXFrameOptionsHeader = true;
            });
    }

    // Secure, HttpOnly, strict same-site and path "/" are what the "__Host-" prefix of the default names requires.
    private static void SecureCookie(CookieBuilder cookie)
    {
        cookie.HttpOnly = true;
        cookie.SecurePolicy = CookieSecurePolicy.Always;
        cookie.SameSite = SameSiteMode.Strict;
        cookie.Path = "/";
    }

    private static Task WriteStatus(HttpResponse response, int statusCode)
    {
        response.StatusCode = statusCode;
        return Task.CompletedTask;
    }

    [GeneratedRegex("^[A-Za-z0-9_-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CookieNamePattern();
}
