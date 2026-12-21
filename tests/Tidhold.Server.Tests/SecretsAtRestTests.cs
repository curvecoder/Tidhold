using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>Second-factor secrets kept encrypted in the database, so that a copy of it does not give them away.</summary>
public sealed class SecretsAtRestTests
{
    private const string IdentityProvider = "[AspNetUserStore]";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task EnableAuthenticator_WhenDone_KeepsTheKeyAndRecoveryCodesEncrypted()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync("alice", AccountSeeder.Password, Token)).Dispose();

        var (sharedKey, codes) = await session.EnableAuthenticatorAsync(Token);

        var stored = await StoredTokensAsync(factory);
        stored.Should().HaveCount(2);
        stored.Should().AllSatisfy(value => value.Should().NotContain(sharedKey).And.NotContain(codes[0]));
    }

    [Fact]
    public async Task StartAsync_WhenAKeyIsStoredInClear_EncryptsItAndKeepsItReadable()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync("alice");
        using (var scope = factory.Services.CreateScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            var alice = await database.Users.SingleAsync(user => user.UserName == "alice", Token);
            database.UserTokens.Add(new IdentityUserToken<Guid> { UserId = alice.Id, LoginProvider = IdentityProvider, Name = "AuthenticatorKey", Value = "JBSWY3DPEHPK3PXP" });
            await database.SaveChangesAsync(Token);
        }

        await factory.Services.GetServices<IHostedService>().OfType<SecretsAtRestUpgrade>().Single().StartAsync(Token);

        (await StoredTokensAsync(factory)).Should().ContainSingle().Which.Should().NotContain("JBSWY3DPEHPK3PXP");
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
            var alice = await users.FindByNameAsync("alice");
            (await users.GetAuthenticatorKeyAsync(alice ?? throw new InvalidOperationException("alice is missing."))).Should().Be("JBSWY3DPEHPK3PXP");
        }
    }

    private static async Task<List<string>> StoredTokensAsync(TidholdServerFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        return await database.UserTokens.Where(token => token.LoginProvider == IdentityProvider)
            .Select(token => token.Value ?? string.Empty)
            .ToListAsync(Token);
    }
}
