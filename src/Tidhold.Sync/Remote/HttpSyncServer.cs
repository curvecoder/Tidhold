using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tidhold.Sync.Local;
using Tidhold.Sync.Planning;
using Tidhold.Sync.Profiles;
using Tidhold.Sync.State;

namespace Tidhold.Sync.Remote;

/// <summary>Talks to a Tidhold server with an app password (ADR 0059).</summary>
internal sealed partial class HttpSyncServer : ISyncServer, IDisposable
{
    private const string DateHeader = "Tidhold-Modified-At";
    private const string DigestHeader = "Tidhold-Sha256";
    private const string AnyTag = "*";
    private const string ReadRight = "read";

    private readonly HttpClient _client;
    private readonly Uri _server;
    private readonly SyncSettings _settings;
    private readonly IPendingUploads _uploads;
    private readonly ITransferMeter _meter;

    public HttpSyncServer(HttpMessageHandler handler, Uri server, string userName, string appPassword, SyncSettings settings, IPendingUploads uploads, ITransferMeter meter)
    {
        _server = server;
        _settings = settings;
        _uploads = uploads;
        _meter = meter;

        // Each request has its own limit, reset by each byte that moves: a large file may take hours.
        _client = new HttpClient(handler) { BaseAddress = server, Timeout = Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{appPassword}")));
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Tidhold-Sync", null));
    }

    public DateTimeOffset? Date { get; private set; }

    /// <summary>The share the files are in, or null for the account's own files.</summary>
    public Guid? Share { get; init; }

    // In the path, not in the query: an older server ignores a query, and would answer with the account's own files.
    private string ReadRoot => Share is { } share ? $"dav-sync/shares/{share}/" : "dav-sync/";

    /// <summary>
    /// A handler that never follows a redirect, which could carry the password to another server, and never sends to a proxy
    /// what is meant for this very computer.
    /// </summary>
    public static HttpMessageHandler CreateHandler(SyncSettings settings, Uri server) => new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = !server.IsLoopback, PooledConnectionLifetime = settings.ConnectionLifetime };

    public async Task<ServerListing> ReadTreeAsync(string path, Action<ServerEntry> take, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, ReadRoot + "tree?path=" + Uri.EscapeDataString(path)), limit).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound && path.Length > 0)
        {
            // Deleted or renamed since it was named. The journal tells what became of it.
            return new ServerListing(string.Empty, IsComplete: false);
        }

        await RefuseAsync(response, limit).ConfigureAwait(false);
        var (cursor, complete, count) = (string.Empty, -1, 0);
        await limit.RunAsync(async token =>
        {
            using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false));
            while (await reader.ReadLineAsync(token).ConfigureAwait(false) is { } line)
            {
                limit.Reset();
                using var json = JsonDocument.Parse(line);
                if (json.RootElement.TryGetProperty("cursor", out var first))
                {
                    cursor = first.GetString() ?? string.Empty;
                }
                else if (json.RootElement.TryGetProperty("complete", out var last))
                {
                    complete = last.GetInt32();
                }
                else
                {
                    take(ReadEntry(json.RootElement));
                    count++;
                }
            }

            return true;
        }).ConfigureAwait(false);
        return new ServerListing(cursor, complete == count);
    }

    public Task<ServerChanges> ReadChangesAsync(string cursor, CancellationToken cancellationToken) =>
        ReadJsonAsync(
            ReadRoot + "changes?since=" + Uri.EscapeDataString(cursor),
            answer => new ServerChanges(
                answer.GetProperty("cursor").GetString() ?? string.Empty,
                answer.GetProperty("reset").GetBoolean(),
                answer.GetProperty("more").GetBoolean(),
                [.. answer.GetProperty("entries").EnumerateArray().Select(ReadEntry)]),
            cancellationToken);

    public Task<ServerEntry> ReadEntryAsync(string path, CancellationToken cancellationToken) =>
        ReadJsonAsync(ReadRoot + "entry?path=" + Uri.EscapeDataString(path), ReadEntry, cancellationToken);

    /// <summary>
    /// What the password opens, as a text without meaning that is the same for each password of the same folder. Asked once,
    /// it also tells whether the address and the password are right. Someone waits for this answer in front of a window, so a
    /// server that limits the requests is told at once.
    /// </summary>
    public Task<string> ReadSpaceAsync(CancellationToken cancellationToken) =>
        ReadJsonAsync(ReadRoot + "space", answer => answer.GetProperty("space").GetString() ?? string.Empty, cancellationToken, mayWait: false);

    public Task<ServerAccess> ReadAccessAsync(CancellationToken cancellationToken) =>
        ReadJsonAsync(
            ReadRoot + "space",
            answer => (Share is null ? new ServerAccess() : new ServerAccess(Same(answer.GetProperty("right").GetString(), ReadRight), answer.GetProperty("onlyFile").GetString())) with { Locked = LockedIn(answer) },
            cancellationToken);

    // A server from before this feature protects nothing, and does not say so.
    private static LockedFolders LockedIn(JsonElement answer) =>
        answer.TryGetProperty("protected", out var folders) && folders.ValueKind == JsonValueKind.Array ? new LockedFolders(folders.EnumerateArray().Select(folder => folder.GetString()).OfType<string>()) : LockedFolders.None;

    /// <summary>What others share with the account. Nothing on a server that cannot synchronise it, nor for a password of one folder.</summary>
    public async Task<IReadOnlyList<RemoteShare>> ReadSharesAsync(CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, "dav-sync/shares"), limit, mayWait: false).ConfigureAwait(false);

        // A server from before this feature gives the page of its site for an address it does not know.
        if (response.StatusCode == HttpStatusCode.NotFound || Same(response.Content.Headers.ContentType?.MediaType, "text/html"))
        {
            return [];
        }

        await RefuseAsync(response, limit).ConfigureAwait(false);
        var shares = await limit.RunAsync(token => ReadBodyAsync<List<ListedShare>>(response, token)).ConfigureAwait(false) ?? [];
        return [.. shares.Select(share => new RemoteShare(share.Id, PlainText.Of(share.Name), PlainText.Of(share.Owner), Same(share.Right, ReadRight), share.IsFile))];
    }

    /// <summary>What each computer of the account leaves out of a folder, or null on a server that does not know it (ADR 0080).</summary>
    public async Task<IReadOnlyList<ComputerChoices>?> ReadChoicesAsync(string folder, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, $"{ReadRoot}choices?folder={Uri.EscapeDataString(folder)}"), limit, mayWait: false).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound || Same(response.Content.Headers.ContentType?.MediaType, "text/html"))
        {
            return null;
        }

        await RefuseAsync(response, limit).ConfigureAwait(false);
        var known = await limit.RunAsync(token => ReadBodyAsync<List<ListedChoices>>(response, token)).ConfigureAwait(false) ?? [];
        return [.. known.Select(choices => new ComputerChoices(choices.Id, PlainText.Of(choices.Computer), choices.IsCommon, choices.ChangedAt, choices.Excluded ?? [], [.. (choices.Filters ?? []).Where(filter => filter.Pattern is { Length: > 0 })]) { SeenAt = choices.SeenAt })];
    }

    /// <summary>
    /// Tells the other computers of the account what this one leaves out of a folder, and returns when that was last changed.
    /// Exclusions taken from another computer keep the date of their change: they must not seem newer than a later one.
    /// </summary>
    public async Task<DateTimeOffset> WriteChoicesAsync(string folder, SyncProfile profile, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(
            () => new HttpRequestMessage(HttpMethod.Put, $"{ReadRoot}choices/{profile.ChoicesId}?folder={Uri.EscapeDataString(folder)}")
            {
                Content = JsonContent.Create(new { profile.Computer, IsCommon = profile.HasSameChoices, Excluded = profile.ExcludedFolders, profile.Filters, ChangedAt = profile.Shared is { } shared && shared.IsCommon == profile.HasSameChoices && shared.IsOf(profile) ? shared.ChangedAt : (DateTimeOffset?)null }),
            },
            limit,
            mayWait: false).ConfigureAwait(false);
        await RefuseAsync(response, limit).ConfigureAwait(false);
        var written = await limit.RunAsync(token => ReadBodyAsync<ListedChoices>(response, token)).ConfigureAwait(false);
        return written?.ChangedAt ?? throw new ServerUnavailableException(ServerProblem.NotSupported, "The server did not say when the exclusions were changed.");
    }

    /// <summary>Takes back what this computer told.</summary>
    public async Task ForgetChoicesAsync(Guid id, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        (await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"{ReadRoot}choices/{id}"), limit, mayWait: false).ConfigureAwait(false)).Dispose();
    }

    /// <summary>
    /// What a folder holds, not below, or nothing when it is not there. Someone waits for it in front of a window.
    /// </summary>
    public async Task<IReadOnlyList<KnownEntry>> ReadFolderAsync(string path, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(MakeRequest, limit, mayWait: false).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound && path.Length > 0)
        {
            return [];
        }

        await RefuseAsync(response, limit, HttpStatusCode.MultiStatus).ConfigureAwait(false);
        return await limit.RunAsync(async token =>
        {
            var answer = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await using (answer.ConfigureAwait(false))
            {
                return await DavListing.ReadAsync(answer, path, token).ConfigureAwait(false);
            }
        }).ConfigureAwait(false);

        HttpRequestMessage MakeRequest()
        {
            var request = new HttpRequestMessage(new HttpMethod("PROPFIND"), DavAddressOf(path));
            request.Headers.Add("Depth", "1");
            return request;
        }
    }

    public async Task<bool> CreateFolderAsync(string path, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(new HttpMethod("MKCOL"), DavAddressOf(path)), limit).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.MethodNotAllowed)
        {
            // Something already has this name: the folder, made meanwhile, or a file.
            return (await ReadEntryAsync(path, cancellationToken).ConfigureAwait(false)).Kind == EntryKind.Folder;
        }

        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            return false;
        }

        await RefuseAsync(response, limit, HttpStatusCode.Created).ConfigureAwait(false);
        return true;
    }

    public Task<string?> UploadAsync(string path, FileInfo file, string tag, CancellationToken cancellationToken) =>
        // The server takes no parts in a share: unfinished uploads would take the places of its owner (ADR 0067).
        file.Length >= _settings.PartsFromBytes && Share is null
            ? UploadInPartsAsync(path, file, tag, cancellationToken)
            : UploadWholeAsync(path, file, tag, cancellationToken);

    public async Task<ServerEntry?> DownloadAsync(string path, string tag, string target, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => AddCondition(new HttpRequestMessage(HttpMethod.Get, DavAddressOf(path)), tag), limit).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.NotFound)
        {
            return null;
        }

        await RefuseAsync(response, limit).ConfigureAwait(false);
        var length = await limit.RunAsync(async token =>
        {
            var body = new ReceivedStream(await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false));
            var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 0, FileOptions.Asynchronous);
            await using (file.ConfigureAwait(false))
            {
                await CopyAsync(body, file, ServerTag.Parse(tag)?.Length ?? long.MaxValue, limit, token).ConfigureAwait(false);
                await Task.Run(() => file.Flush(flushToDisk: true), CancellationToken.None).ConfigureAwait(false);
                return file.Length;
            }
        }).ConfigureAwait(false);

        // The tag carries the length: a cut answer, or one a proxy changed, is not taken for the file.
        var entry = await ReadEntryAsync(path, cancellationToken).ConfigureAwait(false);
        return entry.Kind == EntryKind.File && Same(entry.Tag, tag) && entry.Size == length ? entry : null;
    }

    public async Task<string?> CompareAsync(string path, string tag, FileInfo file, CancellationToken cancellationToken)
    {
        // The tag carries the length: nothing is asked for two files that cannot be the same.
        if (ServerTag.Parse(tag)?.Length != file.Length)
        {
            return null;
        }

        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, ReadRoot + "digests?path=" + Uri.EscapeDataString(path)), limit).ConfigureAwait(false);

        // A server from before this feature, or one that is busy: the download tells as well.
        if (response.StatusCode != HttpStatusCode.OK || !Same(response.Content.Headers.ContentType?.MediaType, "application/x-ndjson"))
        {
            return null;
        }

        return await limit.RunAsync(async token =>
        {
            using var reader = new StreamReader(new ReceivedStream(await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false)));
            return await ContentComparison.ReadAsync(reader, tag, file, _settings.TransferBufferBytes, limit, token).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(string path, string tag, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);

        // A folder has no tag: only the caller's look a moment ago says that it is empty. After a wait, that has to be seen again.
        var isFolder = tag.Length == 0;
        using var response = await SendAsync(MakeRequest, limit, mayWait: !isFolder).ConfigureAwait(false);
        if (isFolder && WaitOf(response) is { } wait)
        {
            await limit.PauseAsync(token => _meter.WaitAsync(wait, token)).ConfigureAwait(false);
            return false;
        }

        switch (response.StatusCode)
        {
            case HttpStatusCode.NotFound:
                return true;
            case HttpStatusCode.PreconditionFailed:
                return false;
            default:
                await RefuseAsync(response, limit, HttpStatusCode.NoContent).ConfigureAwait(false);
                return true;
        }

        HttpRequestMessage MakeRequest()
        {
            var request = new HttpRequestMessage(HttpMethod.Delete, DavAddressOf(path));
            return tag.Length > 0 ? AddCondition(request, tag) : request;
        }
    }

    public async Task<bool> MoveAsync(string from, string to, string tag, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(MakeRequest, limit).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.PreconditionFailed)
        {
            return false;
        }

        await RefuseAsync(response, limit, HttpStatusCode.Created).ConfigureAwait(false);
        return true;

        HttpRequestMessage MakeRequest()
        {
            var request = new HttpRequestMessage(new HttpMethod("MOVE"), DavAddressOf(from));
            request.Headers.Add("Destination", new Uri(_server, DavAddressOf(to)).AbsoluteUri);
            request.Headers.Add("Overwrite", "F");
            return tag.Length > 0 ? AddCondition(request, tag) : request;
        }
    }

    public async Task ListenAsync(Action onSignal, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);

        // The caller listens again later. Told as a wait, it would look as if no file went.
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, ReadRoot + "events"), limit, mayWait: false).ConfigureAwait(false);
        await RefuseAsync(response, limit).ConfigureAwait(false);
        await limit.RunAsync(async token =>
        {
            var isFirst = true;
            var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await foreach (var item in SseParser.Create(stream).EnumerateAsync(token).ConfigureAwait(false))
            {
                limit.Reset();
                if (isFirst || Same(item.EventType, "changed"))
                {
                    onSignal();
                }

                isFirst = false;
            }

            return true;
        }).ConfigureAwait(false);
    }

    public void Dispose() => _client.Dispose();

    private async Task<string?> UploadWholeAsync(string path, FileInfo file, string tag, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        var stamp = SyncFolder.StampOf(file);
        using var response = await SendAsync(() => AddDate(AddCondition(MakeUpload(DavAddressOf(path), file, stamp, 0, file.Length, limit), tag), file), limit).ConfigureAwait(false);
        return await ReadNewTagAsync(response, limit).ConfigureAwait(false);
    }

    private async Task<string?> UploadInPartsAsync(string path, FileInfo file, string tag, CancellationToken cancellationToken)
    {
        var stamp = SyncFolder.StampOf(file);
        var state = await ResumeAsync(path, stamp, cancellationToken).ConfigureAwait(false);
        if (state is null)
        {
            var address = string.Create(CultureInfo.InvariantCulture, $"dav-sync/uploads?path={Uri.EscapeDataString(path)}&size={file.Length}");
            using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
            using var response = await SendAsync(() => AddCondition(new HttpRequestMessage(HttpMethod.Post, address), tag), limit).ConfigureAwait(false);
            if (response.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict)
            {
                return null;
            }

            await RefuseUploadAsync(response, limit).ConfigureAwait(false);
            state = await limit.RunAsync(token => ReadBodyAsync<PartState>(response, token)).ConfigureAwait(false) ?? throw new SyncException("The server began an upload without saying which.");
            _uploads.Remember(path, state.Id, stamp);
        }

        _meter.Skip(state.Received);
        while (state.Received < state.Size)
        {
            state = await SendPartAsync(file, stamp, state, cancellationToken).ConfigureAwait(false);
        }

        // Parts of two versions of the file must not make one. A file that changed is sent again from the start.
        if (!SyncFolder.IsUnchanged(file.FullName, stamp))
        {
            await GiveUpAsync(path, state.Id, cancellationToken).ConfigureAwait(false);
            throw new SyncException($"{path} changed while it was sent.");
        }

        return await PublishAsync(path, file, tag, state.Id, cancellationToken).ConfigureAwait(false);
    }

    private async Task<PartState?> ResumeAsync(string path, string stamp, CancellationToken cancellationToken)
    {
        if (_uploads.Find(path) is not { } pending)
        {
            return null;
        }

        if (!Same(pending.Stamp, stamp))
        {
            await GiveUpAsync(path, pending.Id, cancellationToken).ConfigureAwait(false);
            return null;
        }

        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, $"dav-sync/uploads/{pending.Id}"), limit).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            _uploads.Forget(path);
            return null;
        }

        await RefuseAsync(response, limit).ConfigureAwait(false);
        return await limit.RunAsync(token => ReadBodyAsync<PartState>(response, token)).ConfigureAwait(false);
    }

    private async Task<PartState> SendPartAsync(FileInfo file, string stamp, PartState state, CancellationToken cancellationToken)
    {
        // Parts no larger than what one hash and one try are worth, whatever the server allows.
        var length = Math.Min(Math.Min(state.MaximumPartBytes, _settings.PartsFromBytes), state.Size - state.Received);
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        var address = string.Create(CultureInfo.InvariantCulture, $"dav-sync/uploads/{state.Id}?offset={state.Received}");
        var digest = await DigestOfAsync(file, stamp, state.Received, length, cancellationToken).ConfigureAwait(false);
        using var response = await SendAsync(MakeRequest, limit).ConfigureAwait(false);

        // 409 says where the server stands, when the answer to an earlier part was lost.
        if (response.StatusCode != HttpStatusCode.Conflict)
        {
            await RefuseUploadAsync(response, limit).ConfigureAwait(false);
        }

        var next = await limit.RunAsync(token => ReadBodyAsync<PartState>(response, token)).ConfigureAwait(false);
        return next is not null && next.Received != state.Received ? next : throw new SyncException("The server does not go on with the upload.");

        HttpRequestMessage MakeRequest()
        {
            var request = MakeUpload(address, file, stamp, state.Received, length, limit);
            request.Headers.Add(DigestHeader, digest);
            return request;
        }
    }

    private async Task<string> DigestOfAsync(FileInfo file, string stamp, long offset, long length, CancellationToken cancellationToken)
    {
        var source = Open(file, stamp);
        await using (source.ConfigureAwait(false))
        {
            source.Position = offset;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var rented = new RentedBuffer(_settings.TransferBufferBytes);
            var buffer = rented.Memory;
            for (var left = length; left > 0;)
            {
                var read = await source.ReadAsync(buffer[..(int)Math.Min(left, buffer.Length)], cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new SyncException($"{file.Name} became shorter while it was sent.");
                }

                hash.AppendData(buffer.Span[..read]);
                left -= read;
            }

            return Convert.ToBase64String(hash.GetHashAndReset());
        }
    }

    // Opens the file for this request only, and it is closed with it: a program must not find it held during a wait.
    private HttpRequestMessage MakeUpload(string address, FileInfo file, string stamp, long offset, long length, IdleLimit limit)
    {
        var source = Open(file, stamp);
        source.Position = offset;
        var body = new StreamContent(new WatchedStream(source, limit, _meter, length), _settings.TransferBufferBytes);
        body.Headers.ContentLength = length;
        var request = new HttpRequestMessage(HttpMethod.Put, address) { Content = body };

        // The server says no before a long body is sent, not after.
        request.Headers.ExpectContinue = length > _settings.TransferBufferBytes ? true : null;
        return request;
    }

    private async Task<string?> PublishAsync(string path, FileInfo file, string tag, Guid id, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => AddDate(AddCondition(new HttpRequestMessage(HttpMethod.Post, $"dav-sync/uploads/{id}/publish"), tag), file), limit).ConfigureAwait(false);
        var published = await ReadNewTagAsync(response, limit).ConfigureAwait(false);
        if (published is null)
        {
            await GiveUpAsync(path, id, cancellationToken).ConfigureAwait(false);
        }

        _uploads.Forget(path);
        return published;
    }

    public async Task GiveUpUploadsAsync(Func<string, bool> isGone, CancellationToken cancellationToken)
    {
        foreach (var path in _uploads.ReadPaths().Where(isGone))
        {
            if (_uploads.Find(path) is { } pending)
            {
                await GiveUpAsync(path, pending.Id, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task GiveUpAsync(string path, Guid id, CancellationToken cancellationToken)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);

        // Whatever the answer: the server deletes an upload nobody goes on with after a few days.
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Delete, $"dav-sync/uploads/{id}"), limit).ConfigureAwait(false);
        _uploads.Forget(path);
    }

    private async Task<string?> ReadNewTagAsync(HttpResponseMessage response, IdleLimit limit)
    {
        // 409: the folder that should hold the file is gone.
        if (response.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict)
        {
            return null;
        }

        await RefuseUploadAsync(response, limit).ConfigureAwait(false);
        return response.Headers.ETag is { IsWeak: false } tag ? tag.Tag : throw new SyncException("The server took the file without giving its tag.");
    }

    private static async Task<T?> ReadBodyAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = new ReceivedStream(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false));
        await using (body.ConfigureAwait(false))
        {
            return await JsonSerializer.DeserializeAsync<T>(body, JsonSerializerOptions.Web, cancellationToken).ConfigureAwait(false);
        }
    }

    // Read within the limit, which also turns an answer that makes no sense into an unavailable server.
    private async Task<T> ReadJsonAsync<T>(string address, Func<JsonElement, T> read, CancellationToken cancellationToken, bool mayWait = true)
    {
        using var limit = new IdleLimit(_settings.RequestTimeout, cancellationToken);
        using var response = await SendAsync(() => new HttpRequestMessage(HttpMethod.Get, address), limit, mayWait).ConfigureAwait(false);
        await RefuseAsync(response, limit).ConfigureAwait(false);
        return await limit.RunAsync(async token => read(await ReadBodyAsync<JsonElement>(response, token).ConfigureAwait(false))).ConfigureAwait(false);
    }

    // When the server limits the requests, the same one is made again after the time it asks for. Giving the round up would
    // read the whole folder again each time, and with thousands of files the end would never come.
    private async Task<HttpResponseMessage> SendAsync(Func<HttpRequestMessage> makeRequest, IdleLimit limit, bool mayWait = true)
    {
        while (true)
        {
            var response = await limit.RunAsync(async token =>
            {
                using var request = makeRequest();
                return await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            }).ConfigureAwait(false);
            Date = response.Headers.Date ?? Date;
            if (!mayWait || WaitOf(response) is not { } wait)
            {
                return response;
            }

            response.Dispose();
            await limit.PauseAsync(token => _meter.WaitAsync(wait, token)).ConfigureAwait(false);
        }
    }

    // How long the server asks to wait before the next request, or null. Up to an interval: a wrong value must not stop the
    // synchronisation for days.
    private TimeSpan? WaitOf(HttpResponseMessage response)
    {
        if (response.StatusCode != HttpStatusCode.TooManyRequests || response.Headers.RetryAfter?.Delta is not { } asked || asked <= TimeSpan.Zero)
        {
            return null;
        }

        return asked < _settings.RoundInterval ? asked : _settings.RoundInterval;
    }

    // Without a time to wait, it is not the limit of requests: too many files are half sent, or on their way from other
    // computers. The downloads and the deletions can go on.
    private async Task RefuseUploadAsync(HttpResponseMessage response, IdleLimit limit)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests && response.Headers.RetryAfter is null)
        {
            throw new SyncException(await limit.RunAsync(token => ReadReasonAsync(response, token)).ConfigureAwait(false)) { IsUploadLimit = true };
        }

        await RefuseAsync(response, limit).ConfigureAwait(false);
    }

    // Turns a refusal into what it stops: one entry, or the whole round.
    private async Task RefuseAsync(HttpResponseMessage response, IdleLimit limit, HttpStatusCode? expected = null)
    {
        if (response.IsSuccessStatusCode)
        {
            // A proxy that answers 200 to everything did not write, move or delete anything.
            if (expected is { } status && response.StatusCode != status)
            {
                throw new ServerUnavailableException(ServerProblem.NotSupported, string.Create(CultureInfo.InvariantCulture, $"The server answered {(int)response.StatusCode}, which Tidhold does not."));
            }

            return;
        }

        // A share answers this for a name it does not take as well as once it is taken back. Only its own page tells which.
        var isWriteToShare = Share is not null && response.StatusCode == HttpStatusCode.NotFound && response.RequestMessage is { } request && request.Method != HttpMethod.Get;
        if (isWriteToShare)
        {
            await limit.RunAsync(ReadAccessAsync).ConfigureAwait(false);
        }

        var code = (int)response.StatusCode;
        var reason = await limit.RunAsync(token => ReadReasonAsync(response, token)).ConfigureAwait(false);
        var retry = response.Headers.RetryAfter?.Delta;
        throw code switch
        {
            401 => new ServerUnavailableException(ServerProblem.SignInRefused, reason),
            503 when reason.Contains("unavailable", StringComparison.OrdinalIgnoreCase) => new ServerUnavailableException(ServerProblem.FilesUnavailable, reason, retry),

            // 500 is left to the entry: a file the server fails on each time must not keep the others waiting.
            408 or 429 or 502 or 503 or 504 => new ServerUnavailableException(ServerProblem.Unreachable, reason, retry),
            413 => new SyncException(reason) { IsTooLarge = true },
            404 when isWriteToShare => new SyncException(reason),
            404 when Share is not null => new ServerUnavailableException(ServerProblem.ShareGone, reason),
            404 or (>= 300 and < 400) => new ServerUnavailableException(ServerProblem.NotSupported, reason),
            _ => new SyncException(reason),
        };
    }

    private static async Task<string> ReadReasonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var fallback = string.Create(CultureInfo.InvariantCulture, $"The server answered {(int)response.StatusCode}.");
        if (!Same(response.Content.Headers.ContentType?.MediaType, "application/problem+json"))
        {
            return fallback;
        }

        try
        {
            var problem = await ReadBodyAsync<JsonElement>(response, cancellationToken).ConfigureAwait(false);
            return problem.TryGetProperty("title", out var title) && title.GetString() is { Length: > 0 } text ? PlainText.Of(text) : fallback;
        }
        catch (JsonException)
        {
            // A proxy may cut or replace the body. The status alone still says what to do.
            return fallback;
        }
    }

    // Stops past the length the tag gives: an answer without end must not fill the disk.
    private async Task CopyAsync(Stream source, FileStream target, long length, IdleLimit limit, CancellationToken cancellationToken)
    {
        using var rented = new RentedBuffer(_settings.TransferBufferBytes);
        var buffer = rented.Memory;
        int read;
        while (target.Length <= length && (read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            limit.Reset();
            await target.WriteAsync(buffer[..read], cancellationToken).ConfigureAwait(false);
            _meter.Add(read);
        }
    }

    // An empty file is not opened: on Linux, a pipe or a device has no length either, and would be waited for.
    private static Stream Open(FileInfo file, string stamp)
    {
        if (file.Length == 0)
        {
            return new MemoryStream();
        }

        // On Windows this fails while a program has the file open to write in it: it would be sent half written.
        using (Open(file, FileShare.Read | FileShare.Delete))
        {
            if (!Same(SyncFolder.StampOf(new FileInfo(file.FullName)), stamp))
            {
                throw new SyncException($"{file.Name} changed while it was sent.");
            }

            // From here on the programs may write. Kept out until the end of a long upload, a build or a save would fail.
            // The file is looked at again once it is sent, and one that changed is sent again.
            return Open(file, FileShare.ReadWrite | FileShare.Delete);
        }
    }

    // Without a buffer of its own: whoever reads has one.
    private static FileStream Open(FileInfo file, FileShare share) =>
        new(file.FullName, FileMode.Open, FileAccess.Read, share, bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static ServerEntry ReadEntry(JsonElement json) => new(
        json.GetProperty("path").GetString() ?? string.Empty,
        json.GetProperty("kind").GetString() switch
        {
            "file" => EntryKind.File,
            "folder" => EntryKind.Folder,
            "missing" => EntryKind.Missing,
            _ => EntryKind.Unavailable,
        },
        json.TryGetProperty("tag", out var tag) ? tag.GetString() ?? string.Empty : string.Empty,
        json.TryGetProperty("size", out var size) && size.ValueKind == JsonValueKind.Number ? size.GetInt64() : 0,
        json.TryGetProperty("modifiedAt", out var date) && date.ValueKind == JsonValueKind.String ? date.GetDateTimeOffset() : null);

    private string DavAddressOf(string path) => (Share is { } share ? $"dav-shares/{share}/" : "dav/") + string.Join('/', path.Split('/').Select(Uri.EscapeDataString));

    private static HttpRequestMessage AddCondition(HttpRequestMessage request, string tag)
    {
        request.Headers.TryAddWithoutValidation(tag.Length == 0 ? "If-None-Match" : "If-Match", tag.Length == 0 ? AnyTag : tag);
        return request;
    }

    private static HttpRequestMessage AddDate(HttpRequestMessage request, FileInfo file)
    {
        request.Headers.TryAddWithoutValidation(DateHeader, new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero).ToString("O", CultureInfo.InvariantCulture));
        return request;
    }

    private static bool Same(string? left, string? right) => string.Equals(left, right, StringComparison.Ordinal);

    private sealed record ListedShare(Guid Id, string Name, string Owner, string Right, bool IsFile);

    private sealed record ListedChoices(Guid Id, string Computer, bool IsCommon, DateTimeOffset ChangedAt, IReadOnlyList<string>? Excluded, IReadOnlyList<ExclusionFilter>? Filters, DateTimeOffset? SeenAt = null);

    private sealed record PartState(Guid Id, long Received, long Size, long MaximumPartBytes);
}
