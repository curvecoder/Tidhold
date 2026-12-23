using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Accounts;
using Tidhold.Server.Activity;
using Tidhold.Server.Calendars;
using Tidhold.Server.Data;
using Tidhold.Server.Files;
using Tidhold.Server.Hosting;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Nextcloud;

/// <summary>
/// Applies the request of <c>tidholdctl import-nextcloud</c> at start (ADR 0052): creates the account when it is missing, with
/// the invitation link tidholdctl printed, opens its home, and imports each calendar and address book into the collection of
/// the same name. What it did goes to a result file next to the request, which tidholdctl reads as the service account before
/// it copies the files. A request that cannot be applied is moved aside and its reason logged.
/// </summary>
internal sealed partial class NextcloudImportRequest(
    IServiceScopeFactory scopes,
    IOptions<MigrationOptions> options,
    IOptions<StorageOptions> storage,
    IOptions<AccountOptions> accounts,
    IRequestFileAuthorCheck authors,
    TimeProvider clock,
    ILogger<NextcloudImportRequest> logger) : IHostedService
{
    /// <summary>Extension of the file the server writes next to the request.</summary>
    public const string ResultExtension = ".result";

    public Task StartAsync(CancellationToken cancellationToken) => ApplyAsync(cancellationToken);

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Applies the request file, if there is one.</summary>
    public async Task ApplyAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(storage.Value.DataDirectory, options.Value.NextcloudImportRequestFile);
        var request = new StartRequestFile(path, authors, logger);
        var tooLarge = $"it is larger than {MigrationOptions.SectionName}:MaximumRequestBytes. Raise it, or import the calendars and contacts of this account from the Calendars and contacts screen.";
        if (await request.ReadAsync(options.Value.MaximumRequestBytes, tooLarge, cancellationToken).ConfigureAwait(false) is not { } lines)
        {
            return;
        }

        var (order, error) = NextcloudImportOrder.Parse(lines);
        var refusal = order is null ? error ?? "it cannot be read." : Expired(order);
        if (order is null || refusal is not null)
        {
            request.Refuse(refusal ?? "it cannot be read.");
            return;
        }

        var scope = scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var (result, failure) = await ImportAsync(scope.ServiceProvider, order, cancellationToken).ConfigureAwait(false);
            if (result is null)
            {
                request.Refuse(failure ?? "it could not be applied.");
                return;
            }

            await File.WriteAllTextAsync(path + ResultExtension, result, cancellationToken).ConfigureAwait(false);
        }

        LogImported(order.UserName, order.Collections.Count);
        request.Delete();
    }

    private string? Expired(NextcloudImportOrder order)
    {
        var now = clock.GetUtcNow();
        if (order.ExpiresAt <= now)
        {
            return "its link has already expired. Run tidholdctl import-nextcloud again.";
        }

        return order.ExpiresAt > now + accounts.Value.InvitationLifetime
            ? $"its link would work for longer than {AccountOptions.SectionName}:InvitationLifetime. Give tidholdctl a shorter Tidhold:Migration:InvitationLinkLifetime."
            : null;
    }

    private static async Task<(string? Result, string? Refusal)> ImportAsync(IServiceProvider services, NextcloudImportOrder order, CancellationToken cancellationToken)
    {
        var users = services.GetRequiredService<UserManager<TidholdUser>>();
        var existing = await users.FindByNameAsync(order.UserName).ConfigureAwait(false);
        if (existing is { IsServiceAccount: true })
        {
            return (null, $"{order.UserName} is a service account, which has no files of its own to receive.");
        }

        var (user, refusal) = existing is null ? await CreateAsync(services, order, cancellationToken).ConfigureAwait(false) : (existing, null);
        if (user is null)
        {
            return (null, refusal);
        }

        var home = await services.GetRequiredService<FileAccessPolicy>()
            .AuthorizeAsync(user.Id, FileSpace.Home, RelativePath.Root, SpaceAccess.Write, cancellationToken)
            .ConfigureAwait(false);
        if (home.Grant is null)
        {
            return (null, $"the home of {order.UserName} cannot be written ({home.Refusal}). Run tidholdctl import-nextcloud again once it can.");
        }

        var result = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"account={(existing is null ? "created" : "existing")}\n")
            .Append(CultureInfo.InvariantCulture, $"home={home.Grant.RootPath}\n");
        if (existing is null)
        {
            result.Append(CultureInfo.InvariantCulture, $"link-expires-at={order.ExpiresAt:O}\n");
        }

        foreach (var collection in order.Collections)
        {
            var line = await ImportCollectionAsync(services, user.Id, collection, cancellationToken).ConfigureAwait(false);
            result.Append(CultureInfo.InvariantCulture, $"collection={line}\n");
        }

        // tidholdctl copies the files outside the server, which cannot check them against the quota: it is told the room left.
        var quotas = services.GetRequiredService<StorageQuotaService>();
        if (await quotas.LimitOfAsync(user.Id, cancellationToken).ConfigureAwait(false) is { } limit)
        {
            var used = await quotas.UsageOfAsync(user.Id, cancellationToken).ConfigureAwait(false);
            result.Append(CultureInfo.InvariantCulture, $"space-left={Math.Max(0, limit - used)}\n");
        }

        return (result.ToString(), null);
    }

    // One transaction: an account without its invitation link would be left without any way in.
    private static async Task<(TidholdUser? User, string? Refusal)> CreateAsync(IServiceProvider services, NextcloudImportOrder order, CancellationToken cancellationToken)
    {
        var database = services.GetRequiredService<TidholdDbContext>();
        var users = services.GetRequiredService<UserManager<TidholdUser>>();
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var displayName = order.DisplayName.Trim();
            var user = new TidholdUser
            {
                UserName = order.UserName,
                DisplayName = displayName.Length > 0 ? displayName : order.UserName,
                NotificationEmail = EmailAddress.Parse(order.Email)?.Value,
            };
            var created = await users.CreateAsync(user).ConfigureAwait(false);
            if (!created.Succeeded)
            {
                var reasons = string.Join(' ', created.Errors.Select(failure => failure.Description));
                return (null, $"the account {order.UserName} cannot be created: {reasons} Choose another name with --into.");
            }

            await services.GetRequiredService<AccountLinkService>()
                .StoreAsync(user.Id, AccountLinkPurpose.Invitation, order.TokenHash, order.ExpiresAt, cancellationToken)
                .ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return (user, null);
        }
    }

    // Tab separated: the kind, the name, the counts of the import report, then why it stopped or was refused, if it was.
    private static async Task<string> ImportCollectionAsync(IServiceProvider services, Guid userId, NextcloudCollection collection, CancellationToken cancellationToken)
    {
        var kind = collection.Kind == PimKind.Calendar ? "calendar" : "address-book";
        var name = string.Concat(collection.Name.Where(character => !char.IsControl(character)));
        var store = services.GetRequiredService<PimCollectionStore>();
        if (!store.IsValidName(collection.Name))
        {
            return $"{kind}\t{name}\t0\t0\t0\t0\tinvalid-name";
        }

        var collectionId = await FindOrCreateAsync(services, userId, collection, cancellationToken).ConfigureAwait(false);
        if (collectionId is not { } id)
        {
            return $"{kind}\t{name}\t0\t0\t0\t0\ttoo-many-collections";
        }

        using var content = new MemoryStream(collection.Content, writable: false);
        var imported = await services.GetRequiredService<PimImporter>()
            .ImportAsync(userId, id, content, collection.Content.Length, cancellationToken)
            .ConfigureAwait(false);
        if (imported.Report is not { } report)
        {
            return $"{kind}\t{name}\t0\t0\t0\t0\t{imported.Refusal}";
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{kind}\t{name}\t{report.Imported}\t{report.Updated}\t{report.Unchanged}\t{report.RefusedCount}\t{report.Stopped}");
    }

    // The collection of the same name is filled again on a second run, so that nothing is imported twice.
    private static async Task<Guid?> FindOrCreateAsync(IServiceProvider services, Guid userId, NextcloudCollection collection, CancellationToken cancellationToken)
    {
        var existing = await services.GetRequiredService<TidholdDbContext>().PimCollections.AsNoTracking()
            .Where(stored => stored.OwnerId == userId && stored.Kind == collection.Kind && stored.Name == collection.Name && stored.DeletedAt == null)
            .Select(stored => (Guid?)stored.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            return existing;
        }

        var store = services.GetRequiredService<PimCollectionStore>();
        if (await store.CreateAsync(userId, collection.Kind, collection.Name, cancellationToken).ConfigureAwait(false) is not { } created)
        {
            return null;
        }

        if (PimCollectionChange.IsColor(collection.Color))
        {
            await store.ChangeAsync(userId, created.Id, name: null, collection.Color, cancellationToken).ConfigureAwait(false);
        }

        return created.Id;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "tidholdctl imported a Nextcloud account into {UserName}, with {Collections} calendars and address books.")]
    private partial void LogImported(string userName, int collections);
}
