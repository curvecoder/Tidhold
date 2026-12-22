using System.Net;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Tidhold.Server.Blocking;
using Tidhold.Server.Data;
using Tidhold.Server.Network;
using Tidhold.Server.Settings;

namespace Tidhold.Server.Access;

/// <summary>The allowed networks lists as an administrator manages them (ADR 0039).</summary>
internal static class AllowedNetworksEndpoints
{
    // Matches the database column. A longer text cannot be a network.
    private const int NetworkMaximumLength = 64;

    public static RouteGroupBuilder MapAllowedNetworksEndpoints(this RouteGroupBuilder administration)
    {
        var allowed = administration.MapGroup("/allowed-networks");
        allowed.MapGet(string.Empty, ShowAsync);
        allowed.MapPut("/{list}", ReplaceAsync);
        return administration;
    }

    private static async Task<IResult> ShowAsync(
        HttpContext context, AllowedNetworksEditor editor, AllowedNetworkLists lists, IOptions<AllowedNetworksOptions> options, IOptions<Administration.AdministrationOptions> settingsFile)
    {
        var cancellationToken = context.RequestAborted;
        var administration = lists.AdministrationFromSettingsFile
            ? settingsFile.Value.AllowedNetworks
            : await editor.StoredAsync(AllowedNetworkList.Administration, cancellationToken).ConfigureAwait(false);
        var signedInArea = await editor.StoredAsync(AllowedNetworkList.SignedInArea, cancellationToken).ConfigureAwait(false);
        return TypedResults.Ok(new AllowedNetworksView(
            administration,
            lists.AdministrationFromSettingsFile,
            signedInArea,
            ClientAddressFormatter.Format(context.Connection.RemoteIpAddress),
            options.Value.MaximumEntries));
    }

    private static async Task<IResult> ReplaceAsync(
        HttpContext context,
        string list,
        AllowedNetworksChange change,
        AllowedNetworksEditor editor,
        AllowedNetworkLists lists,
        SensitiveChangeCheck sensitive,
        UserManager<TidholdUser> users,
        IOptions<AllowedNetworksOptions> options)
    {
        if (AllowedNetworkListName.Parse(list) is not { } target)
        {
            return TypedResults.NotFound();
        }

        if (sensitive.Refusal(context) is { } refusal)
        {
            return refusal;
        }

        if (target == AllowedNetworkList.Administration && lists.AdministrationFromSettingsFile)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                detail: "The administration networks are set in the settings file, under Tidhold:Administration:AllowedNetworks. Change them there.");
        }

        var (networks, error) = Read(change.Networks ?? [], options.Value.MaximumEntries);
        if (error is not null)
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["networks"] = [error] });
        }

        if (LeavesOut(networks, context.Connection.RemoteIpAddress) is { } yourAddress)
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict,
                detail: $"This list does not contain your own address, {yourAddress}. Add it, or you would lose access at once.");
        }

        var author = new AllowedNetworksAuthor(
            context.User.Identity?.Name ?? string.Empty,
            Guid.TryParse(users.GetUserId(context.User), out var actorId) ? actorId : null,
            context.Connection.RemoteIpAddress,
            context.Request.Path.Value ?? "/");
        await editor.ReplaceAsync(target, [.. networks.Select(network => network.ToString())], author, context.RequestAborted).ConfigureAwait(false);
        return TypedResults.NoContent();
    }

    /// <summary>The networks, without repeats, or the error that refuses the list.</summary>
    private static (List<IPNetwork> Networks, string? Error) Read(IReadOnlyList<string> entries, int maximumEntries)
    {
        List<IPNetwork> networks = [];
        foreach (var entry in entries)
        {
            if (entry.Length > NetworkMaximumLength || BlockedRange.Parse(entry) is not { } network)
            {
                return (networks, "Enter networks such as 192.168.1.0/24, or single addresses.");
            }

            if (!networks.Contains(network))
            {
                networks.Add(network);
            }
        }

        return networks.Count <= maximumEntries ? (networks, null) : (networks, $"A list holds at most {maximumEntries} networks.");
    }

    // A list the caller is not inside would refuse the very next request, including the one that could undo it. An empty list
    // restricts nothing and is always accepted. The address is the one seen after the trusted proxies, as every check sees it.
    private static string? LeavesOut(List<IPNetwork> networks, IPAddress? caller)
    {
        var list = new NetworkAllowList(networks);
        return list.Allows(caller) ? null : ClientAddressFormatter.Format(caller);
    }
}
