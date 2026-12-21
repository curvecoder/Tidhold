using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>An administrator signed in with two factors, the only kind of session administration answers to.</summary>
internal static class AdministratorSession
{
    public const string UserName = "root";

    public static async Task<ApiSession> StartAsync(TidholdServerFactory factory, CancellationToken cancellationToken, string? clientAddress = null)
    {
        await factory.CreateUserAsync(UserName, isAdministrator: true);
        var session = await ApiSession.StartAsync(factory, cancellationToken, clientAddress);
        (await session.SignInAsync(UserName, AccountSeeder.Password, cancellationToken)).Dispose();
        await session.EnableAuthenticatorAsync(cancellationToken);
        return session;
    }

    /// <summary>Types the password and the authenticator code again, as the settings screen asks before a sensitive change (ADR 0037).</summary>
    public static async Task ReauthenticateAsync(this ApiSession administrator, CancellationToken cancellationToken)
    {
        var code = TotpCalculator.CodeFor(administrator.AuthenticatorKey ?? throw new InvalidOperationException("The administrator has no authenticator."), DateTimeOffset.UtcNow);
        using var response = await administrator.PostAsync("/api/admin/reauthentication", new { password = AccountSeeder.Password, code }, cancellationToken);
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.NoContent, await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>Creates an account the way an administrator does, and returns its id and invitation token.</summary>
    public static async Task<(Guid Id, string Token)> InviteAsync(this ApiSession administrator, string userName, CancellationToken cancellationToken)
    {
        using var response = await administrator.PostAsync("/api/admin/users", new { userName, displayName = userName, isAdministrator = false }, cancellationToken);
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.Created, await response.Content.ReadAsStringAsync(cancellationToken));
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
        return (body.GetProperty("user").GetProperty("id").GetGuid(), body.GetProperty("link").GetProperty("token").GetString() ?? string.Empty);
    }

    public static Task<HttpResponseMessage> SetPasswordWithLinkAsync(this ApiSession session, string token, string newPassword, CancellationToken cancellationToken) =>
        session.PostAsync("/api/auth/link/password", new { token, newPassword }, cancellationToken);
}
