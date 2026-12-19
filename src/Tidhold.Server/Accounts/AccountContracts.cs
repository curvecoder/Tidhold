namespace Tidhold.Server.Accounts;

/// <summary>What the interface needs after each change of sign-in: the token for the next requests and who is signed in.</summary>
internal sealed record SignInState(string AntiforgeryToken, bool SetupRequired, AccountProfile? User);

internal sealed record AccountProfile(string UserName, string DisplayName, bool IsAdministrator);

internal sealed record SetupRequest(string SetupCode, string UserName, string DisplayName, string Password);

internal sealed record SignInRequest(string UserName, string Password, bool RememberMe);

internal sealed record SignInResponse(string Result);

internal sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
