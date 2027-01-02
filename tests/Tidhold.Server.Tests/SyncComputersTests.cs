using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>The linked folders and settings of each computer, to find them again after a new installation (ADR 0082).</summary>
public sealed class SyncComputersTests
{
    private static readonly Guid Desktop = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Laptop = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_WhenAComputerWroteItsSettings_GivesThemBackAsTheyWere()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");

        (await WriteAsync(client, Desktop, "DESKTOP", new { folders = new[] { new { folder = "D:/Files" } } })).Should().Be(HttpStatusCode.NoContent);

        var found = (await ListAsync(client)).Should().ContainSingle().Subject;
        found.GetProperty("id").GetGuid().Should().Be(Desktop);
        found.GetProperty("name").GetString().Should().Be("DESKTOP");
        found.GetProperty("content").GetProperty("folders")[0].GetProperty("folder").GetString().Should().Be("D:/Files");
    }

    [Fact]
    public async Task Write_WhenTheSameComputerWritesAgain_KeepsOneAndTheDateOfItsLastChange()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await WriteAsync(client, Desktop, "DESKTOP", new { a = 1 });
        var first = (await ListAsync(client))[0].GetProperty("changedAt").GetDateTimeOffset();

        await WriteAsync(client, Desktop, "DESKTOP", new { a = 1 });
        var same = (await ListAsync(client)).Should().ContainSingle().Subject.GetProperty("changedAt").GetDateTimeOffset();
        await WriteAsync(client, Desktop, "DESKTOP", new { a = 2 });
        var changed = (await ListAsync(client)).Should().ContainSingle().Subject.GetProperty("changedAt").GetDateTimeOffset();

        same.Should().Be(first);
        changed.Should().BeAfter(first);
    }

    [Fact]
    public async Task List_WhenAnotherAccountAsks_TellsNothingAndForgetsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var ben = await ShareTestSession.SignInAsync(factory, "ben");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        using var other = await DeviceAsync(factory, ben, "ben", "PC");
        await WriteAsync(client, Desktop, "DESKTOP", new { a = 1 });

        (await ListAsync(other)).Should().BeEmpty();
        await WriteAsync(other, Desktop, "BEN", new { a = 2 });
        await other.DeleteAsync(new Uri($"/dav-sync/computers/{Desktop}", UriKind.Relative), Token);

        (await ListAsync(client)).Should().ContainSingle().Which.GetProperty("name").GetString().Should().Be("DESKTOP");
    }

    // The paths of the computer may name folders that such a password must not know.
    [Fact]
    public async Task List_WhenTheAppPasswordIsLimitedToAFolder_IsNotFound()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var whole = await DeviceAsync(factory, ana, "ana", "PC");
        await ana.CreateFolderAsync("Music");
        using var limited = await FolderDeviceAsync(factory, ana, "ana", "Music");
        await WriteAsync(whole, Desktop, "DESKTOP", new { a = 1 });

        (await limited.GetAsync(Computers, Token)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await WriteAsync(limited, Laptop, "RADIO", new { a = 1 })).Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Write_WhenItIsNotAnObjectOrTooLongOrHasNoName_IsRefused()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumComputerBytes"] = "1024" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");

        (await WriteAsync(client, Desktop, "DESKTOP", new[] { 1 })).Should().Be(HttpStatusCode.BadRequest);
        (await WriteAsync(client, Desktop, string.Empty, new { a = 1 })).Should().Be(HttpStatusCode.BadRequest);
        (await WriteAsync(client, Desktop, "DESKTOP", new { a = new string('x', 2000) })).Should().Be(HttpStatusCode.BadRequest);
        (await ListAsync(client)).Should().BeEmpty();
    }

    [Fact]
    public async Task Write_WhenTheAccountHasTooMany_ForgetsTheOneSilentForLongest()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumComputersPerAccount"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");

        await WriteAsync(client, Desktop, "DESKTOP", new { a = 1 });
        await WriteAsync(client, Laptop, "LAPTOP", new { a = 1 });

        (await ListAsync(client)).Should().ContainSingle().Which.GetProperty("name").GetString().Should().Be("LAPTOP");
    }

    [Fact]
    public async Task Forget_WhenTheUserNoLongerWantsIt_DeletesIt()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await WriteAsync(client, Desktop, "DESKTOP", new { a = 1 });

        (await client.DeleteAsync(new Uri($"/dav-sync/computers/{Desktop}", UriKind.Relative), Token)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await ListAsync(client)).Should().BeEmpty();
    }

    private static Uri Computers => new("/dav-sync/computers", UriKind.Relative);

    private static async Task<HttpStatusCode> WriteAsync(HttpClient client, Guid id, string name, object content) =>
        (await client.PutAsJsonAsync(new Uri($"/dav-sync/computers/{id}", UriKind.Relative), new { name, content }, Token)).StatusCode;

    private static async Task<List<JsonElement>> ListAsync(HttpClient client) =>
        await client.GetFromJsonAsync<List<JsonElement>>(Computers, Token) ?? [];
}
