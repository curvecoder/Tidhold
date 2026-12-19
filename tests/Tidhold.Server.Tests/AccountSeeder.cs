using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>Creates accounts directly through Identity, for tests that are not about creating them.</summary>
internal static class AccountSeeder
{
    public const string Password = "correct horse battery";

    public static async Task<Guid> CreateUserAsync(this TidholdServerFactory factory, string userName, bool isAdministrator = false)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        var user = new TidholdUser { UserName = userName, DisplayName = userName };
        (await users.CreateAsync(user, Password)).Succeeded.Should().BeTrue();
        if (isAdministrator)
        {
            (await users.AddToRoleAsync(user, AccountRoles.Administrator)).Succeeded.Should().BeTrue();
        }

        return user.Id;
    }

    public static async Task<TidholdUser> FindUserAsync(this TidholdServerFactory factory, string userName)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        return await users.FindByNameAsync(userName) ?? throw new InvalidOperationException($"No user {userName}.");
    }
}
