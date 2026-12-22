using Microsoft.Extensions.Options;
using Tidhold.Server.Activity;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Access;

/// <summary>
/// Empties the lists that <c>tidholdctl allowed-networks clear</c> named in the request file, at start, then deletes the file
/// (ADR 0039). An administrator locked out by a list gets back in without a database tool, and the change is logged and told
/// to the administrators like any other.
/// </summary>
internal sealed partial class AllowedNetworksClearRequest(
    IServiceScopeFactory scopes,
    IOptions<AllowedNetworksOptions> options,
    IOptions<StorageOptions> storage,
    ILogger<AllowedNetworksClearRequest> logger) : IHostedService
{
    /// <summary>Path of the request file. A relative setting is inside the data directory.</summary>
    public string RequestPath => Path.Combine(storage.Value.DataDirectory, options.Value.ClearRequestFile);

    public Task StartAsync(CancellationToken cancellationToken) => ApplyAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Empties the lists named in the request file, if there is one, then deletes it.</summary>
    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        var path = RequestPath;
        if (!File.Exists(path))
        {
            return;
        }

        string[] lines;
        try
        {
            lines = await File.ReadAllLinesAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The server still starts: refusing to start would lock out everyone, not only the administrator. tidholdctl sees
            // the file still there and says the request was not applied.
            LogUnreadable(exception, path);
            return;
        }

        var lists = lines.Select(AllowedNetworkListName.Parse).OfType<AllowedNetworkList>().Distinct().ToList();
        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var editor = scope.ServiceProvider.GetRequiredService<AllowedNetworksEditor>();
            foreach (var list in lists)
            {
                await editor.ReplaceAsync(list, [], new AllowedNetworksAuthor(ActivityRecorder.ControlToolName, ActorId: null, ClientAddress: null, ActivityRecorder.ControlToolName), cancellationToken)
                    .ConfigureAwait(false);
                LogCleared(AllowedNetworkListName.Of(list));
            }
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The lists are empty already. A file left in place empties them again at the next start, which changes nothing
            // unless an administrator filled them since, and tidholdctl reports it.
            LogNotDeleted(exception, path);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "tidholdctl emptied the allowed networks list {List}.")]
    private partial void LogCleared(string list);

    [LoggerMessage(Level = LogLevel.Error, Message = "The request to empty the allowed networks lists, {Path}, could not be read.")]
    private partial void LogUnreadable(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "The request to empty the allowed networks lists, {Path}, was applied but could not be deleted.")]
    private partial void LogNotDeleted(Exception exception, string path);
}
