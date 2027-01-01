using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AwesomeAssertions;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>What each computer leaves out of a folder, for the other computers of the same account (ADR 0080).</summary>
public sealed class SyncChoicesTests
{
    private static readonly Guid Desktop = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Laptop = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_WhenAnotherComputerWroteItsChoices_TellsThemForThatFolderOnly()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");

        (await WriteAsync(client, Desktop, "DESKTOP", "Perso", "old", "*.tmp")).Should().Be(HttpStatusCode.OK);

        var found = (await ListAsync(client, "Perso")).Should().ContainSingle().Subject;
        found.GetProperty("id").GetGuid().Should().Be(Desktop);
        found.GetProperty("computer").GetString().Should().Be("DESKTOP");
        found.GetProperty("excluded")[0].GetString().Should().Be("old");
        found.GetProperty("filters")[0].GetProperty("pattern").GetString().Should().Be("*.tmp");
        (await ListAsync(client, string.Empty)).Should().BeEmpty();
    }

    // A client compares the dates to know what is new since the user last looked.
    [Fact]
    public async Task Write_WhenNothingChanged_KeepsTheDateOfTheLastChange()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await WriteAsync(client, Desktop, "DESKTOP", "Perso", "old", "*.tmp");
        await WriteAsync(client, Laptop, "LAPTOP", "Perso", "old", "*.tmp");
        var before = DatesOf(await ListAsync(client, "Perso"));

        await WriteAsync(client, Desktop, "DESKTOP", "Perso", "old", "*.tmp");
        await WriteAsync(client, Laptop, "LAPTOP", "Perso", "older", "*.tmp");
        var after = DatesOf(await ListAsync(client, "Perso"));

        (await ListAsync(client, "Perso")).Should().OnlyContain(choices => choices.GetProperty("seenAt").GetDateTimeOffset() >= before[Laptop], "both said again that they have them");
        after[Desktop].Should().Be(before[Desktop]);
        after[Laptop].Should().BeAfter(before[Laptop]);
    }

    // Taken from another computer, they must not seem newer than what it changed since.
    [Fact]
    public async Task Write_WhenTakenFromAnotherComputer_KeepsTheDateOfItsChangeButNeverALaterOne()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await WriteAsync(client, Desktop, "DESKTOP", "Perso", "old", "*.tmp");
        var changed = DatesOf(await ListAsync(client, "Perso"))[Desktop];

        await WriteAsync(client, Laptop, "LAPTOP", "Perso", "old", "*.tmp", changedAt: changed);
        var taken = DatesOf(await ListAsync(client, "Perso"))[Laptop];
        await WriteAsync(client, Laptop, "LAPTOP", "Perso", "new", "*.tmp", changedAt: changed.AddYears(1));
        var later = DatesOf(await ListAsync(client, "Perso"))[Laptop];

        taken.Should().Be(changed);
        later.Should().BeAfter(changed).And.BeBefore(changed.AddYears(1));
    }

    [Fact]
    public async Task List_WhenAnotherAccountReadsTheSameShare_TellsNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var ben = await ShareTestSession.SignInAsync(factory, "ben");
        await ana.CreateFolderAsync("Team");
        var share = await ana.ShareAsync("Team");
        (await ana.GrantAsync(share, "user", ben.UserId, "read")).EnsureSuccessStatusCode();
        using var leo = await ShareTestSession.SignInAsync(factory, "leo");
        (await ana.GrantAsync(share, "user", leo.UserId, "read")).EnsureSuccessStatusCode();
        using var his = await DeviceAsync(factory, ben, "ben", "PC");
        using var hers = await DeviceAsync(factory, ana, "ana", "PC");
        using var other = await DeviceAsync(factory, leo, "leo", "PC");

        (await WriteAsync(his, Desktop, "BEN", string.Empty, "secret name", "*.tmp", $"shares/{share}/")).Should().Be(HttpStatusCode.OK, "it changes no file of the share");
        await WriteAsync(hers, Desktop, "ANA", "Team", "mine", "*.tmp");

        (await ListAsync(his, string.Empty, $"shares/{share}/")).Should().ContainSingle();
        (await ListAsync(other, string.Empty, $"shares/{share}/")).Should().BeEmpty("what one leaves out is not for the others of the share");
        await WriteAsync(his, Laptop, "BEN", string.Empty, "private", "*.tmp");
        (await ListAsync(other, string.Empty)).Should().BeEmpty("every account has a top folder");
        (await ListAsync(hers, "Team")).Should().ContainSingle().Which.GetProperty("computer").GetString().Should().Be("ANA", "the same number belongs to another account");
    }

    [Fact]
    public async Task Forget_WhenTheLinkIsGone_DeletesOnlyItsOwn()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var ben = await ShareTestSession.SignInAsync(factory, "ben");
        using var hers = await DeviceAsync(factory, ana, "ana", "PC");
        using var his = await DeviceAsync(factory, ben, "ben", "PC");
        await WriteAsync(hers, Desktop, "ANA", string.Empty, "a", "b");

        (await his.DeleteAsync(new Uri($"/dav-sync/choices/{Desktop}", UriKind.Relative), Token)).Dispose();
        var kept = await ListAsync(hers, string.Empty);
        (await hers.DeleteAsync(new Uri($"/dav-sync/choices/{Desktop}", UriKind.Relative), Token)).Dispose();

        kept.Should().ContainSingle();
        (await ListAsync(hers, string.Empty)).Should().BeEmpty();
    }

    [Fact]
    public async Task Write_WhenThereAreTooManyOrTooLong_ForgetsTheOldestAndRefusesTheLong()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumChoicesPerAccount"] = "1", ["Tidhold:Sync:MaximumChoicesBytes"] = "1024" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        await WriteAsync(client, Desktop, "DESKTOP", string.Empty, "a", "b");
        await WriteAsync(client, Laptop, "LAPTOP", string.Empty, "a", "b");

        var refused = await WriteAsync(client, Laptop, "LAPTOP", string.Empty, new string('a', 2000), "b");
        var unnamed = await WriteAsync(client, Laptop, string.Empty, string.Empty, "a", "b");

        (refused, unnamed).Should().Be((HttpStatusCode.BadRequest, HttpStatusCode.BadRequest));
        (await ListAsync(client, string.Empty)).Should().ContainSingle().Which.GetProperty("id").GetGuid().Should().Be(Laptop);
    }

    private static Dictionary<Guid, DateTimeOffset> DatesOf(IEnumerable<JsonElement> found) =>
        found.ToDictionary(choices => choices.GetProperty("id").GetGuid(), choices => choices.GetProperty("changedAt").GetDateTimeOffset());

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string folder, string space = "") =>
        await client.GetFromJsonAsync<List<JsonElement>>(new Uri($"/dav-sync/{space}choices?folder={folder}", UriKind.Relative), Token) ?? [];

    private static async Task<HttpStatusCode> WriteAsync(HttpClient client, Guid id, string computer, string folder, string excluded, string pattern, string space = "", DateTimeOffset? changedAt = null)
    {
        using var response = await client.PutAsJsonAsync(
            new Uri($"/dav-sync/{space}choices/{id}?folder={folder}", UriKind.Relative),
            new { computer, isCommon = false, excluded = new[] { excluded }, filters = new[] { new { isFolder = false, pattern } }, changedAt },
            Token);
        return response.StatusCode;
    }
}
