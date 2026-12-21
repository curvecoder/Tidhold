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

    public static Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response, CancellationToken cancellationToken) =>
        response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
}
