using System.Net;
using System.Net.Http.Json;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Remote;

/// <summary>What Tidhold keeps of the computers of the account (ADR 0082).</summary>
internal sealed partial class HttpSyncServer
{
    private const string ComputersPath = "dav-sync/computers";

    /// <summary>The computers of the account, or null on a server that does not know them or for a password of one folder.</summary>
    public async Task<IReadOnlyList<SavedComputer>?> ReadComputersAsync(CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, ComputersPath), limit, mayWait: false).ConfigureAwait(false);
        if (IsUnknown(response))
        {
            return null;
        }

        await RefuseAsync(response, limit).ConfigureAwait(false);
        var found = await limit.RunAsync(token => ReadBodyAsync<List<ListedComputer>>(response, token)).ConfigureAwait(false) ?? [];
        return [.. found.OfType<ListedComputer>().Select(computer => new SavedComputer(
            computer.Id,
            PlainText.Of(computer.Name ?? string.Empty),
            computer.SeenAt,
            [.. (computer.Content?.Folders ?? []).OfType<SavedFolder>().Select(folder => folder.Complete())],
            computer.Content?.Settings ?? new SavedSettings()))];
    }

    /// <summary>Keeps the folders and settings of this computer. False when the server does not.</summary>
    public async Task<bool> WriteComputerAsync(Guid id, string name, SavedContent content, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Put, $"{ComputersPath}/{id}") { Content = JsonContent.Create(new { name, content }) }, limit, mayWait: false).ConfigureAwait(false);
        if (IsUnknown(response))
        {
            return false;
        }

        await RefuseAsync(response, limit).ConfigureAwait(false);
        return true;
    }

    public async Task ForgetComputerAsync(Guid id, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"{ComputersPath}/{id}"), limit, mayWait: false).ConfigureAwait(false);
        if (!IsUnknown(response))
        {
            await RefuseAsync(response, limit).ConfigureAwait(false);
        }
    }

    // A server from before this feature gives the page of its site for an address it does not know, or refuses to write there.
    private static bool IsUnknown(HttpResponseMessage response) =>
        response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed || Same(response.Content.Headers.ContentType?.MediaType, "text/html");

    private sealed record ListedComputer(Guid Id, string? Name, DateTimeOffset SeenAt, SavedContent? Content);
}
