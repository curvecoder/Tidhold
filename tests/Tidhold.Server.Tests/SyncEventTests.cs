using System.Net;
using AwesomeAssertions;
using static Tidhold.Server.Tests.DavTestClients;

namespace Tidhold.Server.Tests;

/// <summary>The stream that wakes a synchronisation client (ADR 0059).</summary>
public sealed class SyncEventTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stream_WhenAFileChanges_SendsASignalThatNamesNothing()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        using var stream = await OpenAsync(client);

        (await ana.UploadAsync("private.txt")).Dispose();
        var text = await ReadUntilAsync(stream, "event: changed");

        text.Should().Contain("event: changed").And.NotContain("private");
    }

    [Fact]
    public async Task Stream_WithAFolderPassword_StaysSilentAboutTheOtherFolders()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:KeepAliveInterval"] = "00:00:01" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        using var limited = await FolderDeviceAsync(factory, ana, "ana", "Vault");
        using var stream = await OpenAsync(limited);
        await ReadUntilAsync(stream, "event: ping");

        (await ana.UploadAsync("elsewhere.txt")).Dispose();
        var silent = await ReadUntilAsync(stream, "event: ping");
        (await ana.UploadAsync("Vault/inside.txt")).Dispose();
        var told = await ReadUntilAsync(stream, "event: changed");

        silent.Should().NotContain("changed");
        told.Should().Contain("changed");
    }

    [Fact]
    public async Task Stream_WhenTheFolderOfItsPasswordIsRenamed_EndsSoThatTheClientFollowsIt()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:KeepAliveInterval"] = "00:00:01" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.CreateFolderAsync("Vault");
        using var limited = await FolderDeviceAsync(factory, ana, "ana", "Vault");
        using var stream = await OpenAsync(limited);
        await ReadUntilAsync(stream, "event: ping");

        (await ana.MoveAsync("Vault", "Archive")).EnsureSuccessStatusCode();
        await ana.CreateFolderAsync("Vault");
        (await ana.UploadAsync("Vault/another.txt")).Dispose();
        await ReadUntilAsync(stream, "never sent");

        (await stream.ReadLineAsync(Token)).Should().BeNull("the stream ended");
    }

    [Fact]
    public async Task Stream_WhenItsPasswordIsRevoked_Ends()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:KeepAliveInterval"] = "00:00:01" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        var (id, password) = await CreateAppPasswordAsync(ana, "PC");
        using var client = Client(factory, "ana", password);
        using var stream = await OpenAsync(client);

        (await ana.Api.DeleteAsync($"/api/account/app-passwords/{id}", Token)).Dispose();
        var rest = await ReadUntilAsync(stream, "never sent");

        rest.Should().NotContain("changed");
    }

    [Fact]
    public async Task Stream_WhenTheAccountHoldsTheMostAllowed_IsRefusedUntilOneCloses()
    {
        using var factory = new TidholdServerFactory(settings: new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Sync:MaximumStreamsPerAccount"] = "1" });
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var client = await DeviceAsync(factory, ana, "ana", "PC");
        using var stream = await OpenAsync(client);

        using var refused = await client.GetAsync("/dav-sync/events", HttpCompletionOption.ResponseHeadersRead, Token);

        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    private static async Task<StreamReader> OpenAsync(HttpClient client)
    {
        var response = await client.GetAsync("/dav-sync/events", HttpCompletionOption.ResponseHeadersRead, Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return new StreamReader(await response.Content.ReadAsStreamAsync(Token));
    }

    // Reads whole lines up to the one expected, or to the end of the stream.
    private static async Task<string> ReadUntilAsync(StreamReader stream, string expected)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
        limit.CancelAfter(Patience);
        var read = new List<string>();
        while (await stream.ReadLineAsync(limit.Token) is { } line)
        {
            read.Add(line);
            if (line.Contains(expected, StringComparison.Ordinal))
            {
                break;
            }
        }

        return string.Join('\n', read);
    }
}
