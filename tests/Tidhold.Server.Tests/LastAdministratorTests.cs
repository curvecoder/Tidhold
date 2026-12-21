using System.Net;
using System.Security.Claims;
using AwesomeAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Accounts;
using Tidhold.Server.Administration;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

/// <summary>No administration action may leave the instance without an active administrator (ADR 0036).</summary>
public sealed class LastAdministratorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The caller lost the role between the access check and the change, as when another administrator revoked it a moment
    // before: only the rule on the change itself keeps the last administrator.
    [Theory]
    [InlineData("disable")]
    [InlineData("revoke")]
    [InlineData("delete")]
    public async Task Change_WhenTheTargetIsTheLastActiveAdministrator_Answers409(string action)
    {
        using var factory = new TidholdServerFactory();
        var last = await factory.CreateUserAsync("root", isAdministrator: true);
        var caller = await factory.CreateUserAsync("bob");

        var status = await ApplyAsync(factory, action, caller, last);

        status.Should().Be(StatusCodes.Status409Conflict);
        (await ActiveAdministratorsAsync(factory)).Should().Equal(last);
    }

    [Theory]
    [InlineData("disable")]
    [InlineData("revoke")]
    [InlineData("delete")]
    public async Task Change_WhenAnotherActiveAdministratorRemains_Answers204(string action)
    {
        using var factory = new TidholdServerFactory();
        var caller = await factory.CreateUserAsync("root", isAdministrator: true);
        var target = await factory.CreateUserAsync("carol", isAdministrator: true);

        var status = await ApplyAsync(factory, action, caller, target);

        status.Should().Be(StatusCodes.Status204NoContent);
        (await ActiveAdministratorsAsync(factory)).Should().Equal(caller);
    }

    [Fact]
    public async Task Disable_WhenTheOtherAdministratorIsDisabled_Answers409()
    {
        using var factory = new TidholdServerFactory();
        var last = await factory.CreateUserAsync("root", isAdministrator: true);
        var disabled = await factory.CreateUserAsync("carol", isAdministrator: true);
        await factory.DisableAsync(disabled);

        var status = await ApplyAsync(factory, "disable", disabled, last);

        status.Should().Be(StatusCodes.Status409Conflict);
    }

    [Fact]
    public async Task Revoke_WhenTwoAdministratorsRevokeEachOtherAtOnce_KeepsOneAdministrator()
    {
        using var factory = new TidholdServerFactory();
        var ana = await factory.CreateUserAsync("ana", isAdministrator: true);
        var bob = await factory.CreateUserAsync("bob", isAdministrator: true);

        var statuses = await Task.WhenAll(ApplyAsync(factory, "revoke", ana, bob), ApplyAsync(factory, "revoke", bob, ana));

        statuses.Should().BeEquivalentTo([StatusCodes.Status204NoContent, StatusCodes.Status409Conflict]);
        (await ActiveAdministratorsAsync(factory)).Should().ContainSingle();
    }

    [Fact]
    public async Task Revoke_WhenRefusedOverHttp_ExplainsWhyInTheProblem()
    {
        using var factory = new TidholdServerFactory();
        var last = await factory.CreateUserAsync("root", isAdministrator: true);
        var caller = await factory.CreateUserAsync("bob");
        await using var scope = factory.Services.CreateAsyncScope();
        var changes = scope.ServiceProvider.GetRequiredService<UserAccountChanges>();
        var context = ContextOf(scope.ServiceProvider, caller);

        var result = await changes.RevokeAdministratorAsync(context, last);
        await result.ExecuteAsync(context);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync(Token);

        context.Response.StatusCode.Should().Be((int)HttpStatusCode.Conflict);
        body.Should().Contain("This would leave no active administrator.");
    }

    private static async Task<int> ApplyAsync(TidholdServerFactory factory, string action, Guid caller, Guid target)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, caller);
        var result = action switch
        {
            "disable" => await scope.ServiceProvider.GetRequiredService<UserAccountChanges>().DisableAsync(context, target),
            "revoke" => await scope.ServiceProvider.GetRequiredService<UserAccountChanges>().RevokeAdministratorAsync(context, target),
            _ => await scope.ServiceProvider.GetRequiredService<AccountDeletionService>().DeleteAsync(context, target),
        };
        return result is IStatusCodeHttpResult { StatusCode: { } status } ? status : 0;
    }

    private static DefaultHttpContext ContextOf(IServiceProvider services, Guid caller) => new()
    {
        RequestServices = services,
        User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, caller.ToString()), new Claim(ClaimTypes.Name, "caller")], "test")),
        Response = { Body = new MemoryStream() },
    };

    private static async Task<List<Guid>> ActiveAdministratorsAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<TidholdUser>>();
        return [.. (await users.GetUsersInRoleAsync(AccountRoles.Administrator)).Where(user => !user.IsDisabled).Select(user => user.Id)];
    }
}
