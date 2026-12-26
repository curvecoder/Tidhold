using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;

namespace Tidhold.Server.Tests;

public sealed class GoneRowsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SaveIgnoringGoneRows_WhenAShareWasDeletedMeanwhile_SavesTheOthers()
    {
        // A share revoked while its folder moves must not leave the other shares on the old path.
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("a");
        await ana.CreateFolderAsync("b");
        await ana.ShareAsync("a");
        var kept = await ana.ShareAsync("b");
        using var scope = factory.Services.CreateScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        foreach (var share in await database.Shares.ToListAsync(Token))
        {
            share.Path = "moved/" + share.Path;
        }

        await database.Shares.Where(share => share.Id != kept).ExecuteDeleteAsync(Token);
        await database.SaveIgnoringGoneRowsAsync(Token);

        (await database.Shares.AsNoTracking().Select(share => share.Path).ToListAsync(Token)).Should().Equal("moved/b");
    }
}
