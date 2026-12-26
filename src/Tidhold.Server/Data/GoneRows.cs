using Microsoft.EntityFrameworkCore;

namespace Tidhold.Server.Data;

/// <summary>Saving rows that others may delete meanwhile.</summary>
internal static class GoneRows
{
    /// <summary>
    /// Saves the changes and passes over the rows someone deleted since they were read: a link revoked or a version purged
    /// while its folder moves has nothing left to follow. Without this, one such row would undo the changes of all the others,
    /// after the disk has changed.
    /// </summary>
    public static async Task SaveIgnoringGoneRowsAsync(this TidholdDbContext database, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (DbUpdateConcurrencyException exception) when (exception.Entries.Count > 0)
            {
                // Each round lets go of at least one row, so this ends.
                foreach (var gone in exception.Entries)
                {
                    gone.State = EntityState.Detached;
                }
            }
        }
    }
}
