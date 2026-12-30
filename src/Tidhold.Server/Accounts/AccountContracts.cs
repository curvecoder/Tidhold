namespace Tidhold.Server.Accounts;

/// <summary>What the interface needs after each change of sign-in: the token for the next requests and who is signed in.</summary>
/// <param name="Modules">Optional modules switched on, such as <c>chat</c>, which the interface shows (ADR 0002).</param>
internal sealed record SignInState(string AntiforgeryToken, bool SetupRequired, AccountProfile? User, IReadOnlyList<string> Modules);

/// <summary>Who is signed in, as the interface shows it.</summary>
/// <param name="SecondFactorUsed">True when this session was opened with two factors: a password and a code, or a passkey.</param>
/// <param name="Language">Interface language chosen by the user, or null to follow the browser.</param>
internal sealed record AccountProfile(string UserName, string DisplayName, bool IsAdministrator, bool SecondFactorUsed, string? Language);

internal sealed record LanguageRequest(string? Language);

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

/// <summary>
/// The password typed again, with the code of the authenticator app or a passkey assertion, before a sensitive change
/// (ADR 0037). A recovery code is read by the account screen only (ADR 0077).
/// </summary>
internal sealed record ReauthenticationRequest(string Password, string? Code = null, string? Credential = null, string? RecoveryCode = null);

internal sealed record PasskeySummary(string Id, string? Name, DateTimeOffset CreatedAt);

internal sealed record AccountSecurity(bool TwoFactorEnabled, int RecoveryCodesLeft, IReadOnlyList<PasskeySummary> Passkeys);

internal sealed record IssuedAccountLink(string Token, DateTimeOffset ExpiresAt);

internal sealed record AccountLinkRequest(string Token);

internal sealed record AccountLinkPasswordRequest(string Token, string NewPassword);

/// <summary>What the page opened from a link shows before the password is chosen.</summary>
/// <param name="Purpose"><c>invitation</c> or <c>password-reset</c>.</param>
internal sealed record AccountLinkDetails(string Purpose, string UserName, string DisplayName, DateTimeOffset ExpiresAt);
