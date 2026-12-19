namespace Tidhold.Server.Accounts;

/// <summary>What the interface needs after each change of sign-in: the token for the next requests and who is signed in.</summary>
internal sealed record SignInState(string AntiforgeryToken, bool SetupRequired, AccountProfile? User);

/// <summary>Who is signed in, as the interface shows it.</summary>
/// <param name="SecondFactorUsed">True when this session was opened with two factors: a password and a code, or a passkey.</param>
internal sealed record AccountProfile(string UserName, string DisplayName, bool IsAdministrator, bool SecondFactorUsed);

internal sealed record SetupRequest(string SetupCode, string UserName, string DisplayName, string Password);

internal sealed record SignInRequest(string UserName, string Password, bool RememberMe);

internal sealed record SignInResponse(string Result);

internal sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

internal sealed record SecondFactorSignInRequest(string Code, bool RememberMe);

internal sealed record RecoveryCodeSignInRequest(string Code);

internal sealed record CurrentPasswordRequest(string CurrentPassword);

internal sealed record EnableAuthenticatorRequest(string CurrentPassword, string Code);

internal sealed record AuthenticatorKey(string SharedKey, string AuthenticatorUri);

internal sealed record RecoveryCodeList(IReadOnlyList<string> RecoveryCodes);

internal sealed record PasskeyRegistrationRequest(string Credential, string Name, string CurrentPassword);

internal sealed record PasskeySignInRequest(string Credential, bool RememberMe);

internal sealed record PasskeySummary(string Id, string? Name, DateTimeOffset CreatedAt);

internal sealed record AccountSecurity(bool TwoFactorEnabled, int RecoveryCodesLeft, IReadOnlyList<PasskeySummary> Passkeys);
