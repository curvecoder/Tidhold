using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Tests;

/// <summary>Stored password hashes brought to Argon2id at the next sign-in, and the bound on computations (ADR 0043).</summary>
public sealed class PasswordStorageTests
{
    private const string UserName = "alice";
    private const string LinkPassword = "correct horse";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignIn_WhenTheStoredHashIsALegacyIdentityHash_ReplacesItWithArgon2id()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        await StoreHashAsync(factory, new PasswordHasher<TidholdUser>().HashPassword(new TidholdUser(), AccountSeeder.Password));
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.SignInAsync(UserName, AccountSeeder.Password, Token);
        var stored = (await factory.FindUserAsync(UserName)).PasswordHash;

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        stored.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public async Task SignIn_WhenTheStoredHashCostsLessThanTheSettings_ReplacesItWithTheCurrentCost()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        await StoreHashAsync(factory, PasswordHashingTests.Hasher(memoryMegabytes: 1, iterations: 1).HashPassword(new TidholdUser(), AccountSeeder.Password));
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.SignInAsync(UserName, AccountSeeder.Password, Token);
        var stored = (await factory.FindUserAsync(UserName)).PasswordHash;

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        stored.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public async Task ChangePassword_WhenTheCurrentPasswordCheckReplacesALegacyHash_KeepsThisSession()
    {
        // The replacement renews the security stamp: this session must be given the new one or it ends within an interval.
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00" });
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        await StoreHashAsync(factory, new PasswordHasher<TidholdUser>().HashPassword(new TidholdUser(), AccountSeeder.Password));

        using var refused = await session.PostAsync("/api/account/password", new { currentPassword = AccountSeeder.Password, newPassword = "short" }, Token);
        var state = await session.GetStateAsync(Token);
        var stored = (await factory.FindUserAsync(UserName)).PasswordHash;

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        stored.Should().StartWith("$argon2id$", "the check is what replaced the legacy hash");
        state.GetProperty("user").GetProperty("userName").GetString().Should().Be(UserName);
    }

    [Fact]
    public async Task SignIn_WhenEveryHashComputationIsTaken_Answers503WithRetryAfterAndCountsNoFailure()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Passwords:MaximumConcurrentHashes"] = "1",
            ["Tidhold:Passwords:MaximumHashWait"] = "00:00:00.200",
        });
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        var holder = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = factory.Services.GetRequiredService<PasswordHashingGate>().RunAsync(() => holder.Task, Token);

        using var response = await session.SignInAsync(UserName, "wrong password here", Token);
        holder.SetResult(1);
        await held;
        var user = await factory.FindUserAsync(UserName);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Headers.RetryAfter.Should().NotBeNull();
        response.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(1));
        user.AccessFailedCount.Should().Be(0);
        log.Should().NotContain(line => line.Contains("event=sign-in-failed", StringComparison.Ordinal), "an overload says nothing about the password");
    }

    [Fact]
    public void DecoyPasswordHash_WhenAnUnknownUserSignsIn_SpendsTheCostOfAnArgon2idCheck()
    {
        using var factory = new TidholdServerFactory();

        var decoy = factory.Services.GetRequiredService<DecoyPasswordHash>();

        decoy.Hash.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public async Task Unlock_WhenTheLinkPasswordHashIsALegacyIdentityHash_ReplacesItWithArgon2id()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: LinkPassword);
        var legacy = new PasswordHasher<PublicLink>().HashPassword(new PublicLink(), LinkPassword);
        await UpdateLinkHashAsync(factory, legacy);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var unlock = await visitor.UnlockAsync(token, LinkPassword);
        var stored = await ReadLinkHashAsync(factory);

        unlock.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        stored.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public async Task CreateLink_WhenAPasswordIsGiven_StoresAnArgon2idHash()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);

        await ana.LinkAsync("report.pdf", password: LinkPassword);

        (await ReadLinkHashAsync(factory)).Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    private static async Task StoreHashAsync(TidholdServerFactory factory, string hash)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        await database.Users.Where(user => user.UserName == UserName).ExecuteUpdateAsync(set => set.SetProperty(user => user.PasswordHash, hash), Token);
    }

    private static async Task UpdateLinkHashAsync(TidholdServerFactory factory, string hash)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        await database.PublicLinks.ExecuteUpdateAsync(set => set.SetProperty(link => link.PasswordHash, hash), Token);
    }

    private static async Task<string?> ReadLinkHashAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        return await database.PublicLinks.Select(link => link.PasswordHash).SingleAsync(Token);
    }
}
