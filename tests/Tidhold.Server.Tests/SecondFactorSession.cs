using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;

namespace Tidhold.Server.Tests;

/// <summary>Turns the authenticator app on for a signed-in session, as a user does from the account screen.</summary>
internal static class SecondFactorSession
{
    public static async Task<(string SharedKey, string[] RecoveryCodes)> EnableAuthenticatorAsync(this ApiSession session, CancellationToken cancellationToken)
    {
        using var keyResponse = await session.PostAsync("/api/account/authenticator/key", body: null, cancellationToken);
        keyResponse.EnsureSuccessStatusCode();
        var sharedKey = (await keyResponse.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("sharedKey").GetString() ?? string.Empty;

        using var enableResponse = await session.PostAsync(
            "/api/account/authenticator/enable",
            new { currentPassword = AccountSeeder.Password, code = TotpCalculator.CodeFor(sharedKey, DateTimeOffset.UtcNow) },
            cancellationToken);
        enableResponse.IsSuccessStatusCode.Should().BeTrue(await enableResponse.Content.ReadAsStringAsync(cancellationToken));
        var codes = (await enableResponse.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("recoveryCodes")
            .EnumerateArray().Select(code => code.GetString() ?? string.Empty).ToArray();
        await session.GetStateAsync(cancellationToken);
        session.AuthenticatorKey = sharedKey;
        return (sharedKey, codes);
    }

    /// <summary>Gives the password and the code of the app again, as the account screen asks before a second factor changes (ADR 0077).</summary>
    public static async Task ConfirmWithCodeAsync(this ApiSession session, CancellationToken cancellationToken)
    {
        var code = TotpCalculator.CodeFor(session.AuthenticatorKey ?? throw new InvalidOperationException("The session has no authenticator."), DateTimeOffset.UtcNow);
        using var response = await session.PostAsync("/api/account/reauthentication", new { password = AccountSeeder.Password, code }, cancellationToken);
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    /// <summary>Gives the password and a passkey again, as the account screen asks before a second factor changes (ADR 0077).</summary>
    public static async Task ConfirmWithPasskeyAsync(this ApiSession session, SoftwareAuthenticator authenticator, CancellationToken cancellationToken)
    {
        using var options = await session.PostAsync("/api/account/reauthentication/passkey-options", body: null, cancellationToken);
        options.IsSuccessStatusCode.Should().BeTrue();
        var credential = authenticator.GetAssertion(await options.ReadJsonAsync(cancellationToken));
        using var response = await session.PostAsync("/api/account/reauthentication", new { password = AccountSeeder.Password, credential }, cancellationToken);
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync(cancellationToken));
    }

    public static Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response, CancellationToken cancellationToken) =>
        response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
}
