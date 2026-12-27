using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Tidhold.Server.Data;
using Tidhold.Server.Localization;

namespace Tidhold.Server.Calendars;

/// <summary>The calendars and address books of the accounts: made at first use, created, renamed and moved to the trash (ADRs 0045, 0048).</summary>
internal sealed class PimCollectionStore(TidholdDbContext database, ServerTexts texts, IOptions<CalendarOptions> options, TimeProvider time, ILogger<PimCollectionStore> logger)
{
    private static readonly PimKind[] Kinds = [PimKind.Calendar, PimKind.AddressBook];

    /// <summary>
    /// Makes a calendar and an address book for an account that has none, named in its language. Two requests at the same
    /// moment make one of each: the filtered unique index refuses the second.
    /// </summary>
    public async Task EnsureDefaultsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var present = await database.PimCollections.Where(collection => collection.OwnerId == userId && collection.DeletedAt == null)
            .Select(collection => collection.Kind)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var missing = Kinds.Except(present).ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var language = await database.Users.Where(user => user.Id == userId).Select(user => user.Language).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        foreach (var kind in missing)
        {
            await AddDefaultAsync(userId, kind, language ?? ServerTexts.Fallback, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Collections the account holds, those in the trash left out.</summary>
    public Task<int> CountAsync(Guid userId, CancellationToken cancellationToken) =>
        database.PimCollections.CountAsync(collection => collection.OwnerId == userId && collection.DeletedAt == null, cancellationToken);

    /// <summary>
    /// A new collection, or null when the account owns the most it may. The count and the insert run in one transaction that
    /// SQLite opens with the write lock, so that creations arriving at once are counted one after the other.
    /// </summary>
    public async Task<PimCollection?> CreateAsync(Guid userId, PimKind kind, string name, CancellationToken cancellationToken)
    {
        var transaction = await database.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            if (await CountAsync(userId, cancellationToken).ConfigureAwait(false) >= options.Value.MaximumCollectionsPerAccount)
            {
                return null;
            }

            var collection = new PimCollection { Id = Guid.NewGuid(), OwnerId = userId, Kind = kind, Name = name, CreatedAt = time.GetUtcNow() };
            database.PimCollections.Add(collection);
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return collection;
        }
    }

    /// <summary>
    /// Changes the name and the color of a collection its owner holds: a null value is left as it is, an empty color clears
    /// it. False when there is none.
    /// </summary>
    public async Task<bool> ChangeAsync(Guid userId, Guid id, string? name, string? color, CancellationToken cancellationToken)
    {
        var collection = await database.PimCollections.FirstOrDefaultAsync(entry => entry.Id == id && entry.OwnerId == userId && entry.DeletedAt == null, cancellationToken).ConfigureAwait(false);
        if (collection is null)
        {
            return false;
        }

        collection.Name = name ?? collection.Name;
        if (color is not null)
        {
            collection.Color = color.Length == 0 ? null : color;
        }
        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Moves a collection its owner holds to the trash, with its objects and grants kept for a restore (ADR 0048). False when
    /// there is none. It is no longer the one made at first use, so that the account gets a new one if it has no other.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        return await database.PimCollections.Where(entry => entry.Id == id && entry.OwnerId == userId && entry.DeletedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.DeletedAt, (DateTimeOffset?)now).SetProperty(entry => entry.IsDefault, false), cancellationToken)
            .ConfigureAwait(false) > 0;
    }

    /// <summary>Whether a name fits: not blank, no longer than the setting allows, and made of characters every client can read.</summary>
    public bool IsValidName(string name) => name.Length > 0 && name.Length <= options.Value.NameMaximumLength && !name.Any(char.IsControl) && XmlCharacters.AreAllAllowed(name);

    private async Task AddDefaultAsync(Guid userId, PimKind kind, string language, CancellationToken cancellationToken)
    {
        var name = texts.Translate(kind == PimKind.Calendar ? "Calendar" : "Contacts", language);
        var collection = new PimCollection { Id = Guid.NewGuid(), OwnerId = userId, Kind = kind, Name = name, IsDefault = true, CreatedAt = time.GetUtcNow() };
        database.PimCollections.Add(collection);
        try
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception) when (ConstraintViolation.IsUniqueViolation(exception))
        {
            // Another request of the same account made it a moment before: theirs is kept, and this one is dropped.
            database.Entry(collection).State = EntityState.Detached;
            logger.LogDebug(exception, "Another request made the first {Kind} of an account at the same moment.", kind);
        }
    }
}
