using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Tests;

/// <summary>Passwords refused because an attacker would try them first: leaked ones and the account's own names (ADR 0043).</summary>
public sealed class GuessablePasswordTests
{
    // In the shipped list, and long enough for the default minimum length of account passwords.
    private const string LeakedPassword = "qwertyuiop123";
    private const string GoodPassword = "a brand new passphrase";
    private const string LeakedCode = "PasswordLeaked";

    private static readonly LeakedPasswordList List = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("qwertyuiop123")]
    [InlineData("QwertyUIOP123")]
    [InlineData("123456")]
    [InlineData("password")]
    public void Contains_WhenThePasswordIsInTheShippedListWhateverItsCase_ReturnsTrue(string password)
    {
        List.Contains(password).Should().BeTrue();
    }

    [Theory]
    [InlineData(GoodPassword)]
    [InlineData(AccountSeeder.Password)]
    [InlineData("")]
    public void Contains_WhenThePasswordIsNotInTheList_ReturnsFalse(string password)
    {
        List.Contains(password).Should().BeFalse();
    }

    [Fact]
    public async Task Setup_WhenThePasswordHasLeaked_Answers400WithoutCreatingTheAccount()
    {
        using var factory = new TidholdServerFactory();
        using var session = await ApiSession.StartAsync(factory, Token);
        var code = (await File.ReadAllTextAsync(Path.Combine(factory.DataDirectory, "setup-code"), Token)).Trim();

        using var response = await session.PostAsync("/api/setup", new { setupCode = code, userName = "owner", displayName = "Owner", password = LeakedPassword }, Token);

        await ShouldBeRefusedAsync(response, LeakedCode);
    }

    [Fact]
    public async Task Invitation_WhenThePasswordHasLeaked_Answers400AndKeepsTheLink()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var (_, token) = await administrator.InviteAsync("bob", Token);
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var refused = await visitor.SetPasswordWithLinkAsync(token, LeakedPassword, Token);
        using var accepted = await visitor.SetPasswordWithLinkAsync(token, GoodPassword, Token);

        await ShouldBeRefusedAsync(refused, LeakedCode);
        accepted.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task ResetLink_WhenThePasswordHasLeaked_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var bobId = await factory.CreateUserAsync("bob");
        await administrator.ReauthenticateAsync(Token);
        using var issued = await administrator.PostAsync($"/api/admin/users/{bobId}/reset-link", body: null, Token);
        var token = (await issued.ReadJsonAsync(Token)).GetProperty("token").GetString() ?? string.Empty;
        using var visitor = await ApiSession.StartAsync(factory, Token);

        using var response = await visitor.SetPasswordWithLinkAsync(token, LeakedPassword.ToUpperInvariant(), Token);

        await ShouldBeRefusedAsync(response, LeakedCode);
    }

    [Fact]
    public async Task ChangePassword_WhenTheNewPasswordHasLeaked_Answers400()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("alice", AccountSeeder.Password, Token)).Dispose();

        using var response = await session.PostAsync("/api/account/password", new { currentPassword = AccountSeeder.Password, newPassword = LeakedPassword }, Token);

        await ShouldBeRefusedAsync(response, LeakedCode);
    }

    [Theory]
    [InlineData("maximiliankarl")]
    [InlineData("MAXIMILIANKARL")]
    public async Task ChangePassword_WhenTheNewPasswordIsTheUserName_Answers400(string newPassword)
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("maximiliankarl");
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("maximiliankarl", AccountSeeder.Password, Token)).Dispose();

        using var response = await session.PostAsync("/api/account/password", new { currentPassword = AccountSeeder.Password, newPassword }, Token);

        await ShouldBeRefusedAsync(response, "PasswordIsAccountName");
    }

    [Fact]
    public async Task ChangePassword_WhenTheRefusalOfLeakedPasswordsIsOff_AcceptsALeakedPassword()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Passwords:RefuseLeakedPasswords"] = "false",
        });
        await factory.CreateUserAsync("alice");
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("alice", AccountSeeder.Password, Token)).Dispose();

        using var response = await session.PostAsync("/api/account/password", new { currentPassword = AccountSeeder.Password, newPassword = LeakedPassword }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task CreateLink_WhenThePasswordHasLeaked_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);

        using var response = await ana.CreateLinkAsync(new { path = "report.pdf", password = "password1234", expiresAt = DateTimeOffset.UtcNow.AddDays(1) });
        var problem = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.GetProperty("title").GetString().Should().Be("This password is in a list of leaked passwords. Choose another one.");
    }

    private static async Task ShouldBeRefusedAsync(HttpResponseMessage response, string code)
    {
        var problem = await response.ReadJsonAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        problem.TryGetProperty("errors", out var errors).Should().BeTrue();
        errors.ValueKind.Should().Be(JsonValueKind.Object);
        errors.TryGetProperty(code, out _).Should().BeTrue($"the errors are {errors}");
    }
}
