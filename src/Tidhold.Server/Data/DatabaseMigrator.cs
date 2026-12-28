using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Tidhold.Server.Data;

/// <summary>
/// Brings the database to the schema of this version before the server accepts requests, after copying it when the update
/// changes an existing schema, so that a failed update can be rolled back with the copy.
/// </summary>
internal sealed class DatabaseMigrator(
    IServiceScopeFactory scopeFactory,
    DatabaseLocation location,
    DatabaseBackupWriter backupWriter,
    DatabaseBackupRetention retention,
    ILogger<DatabaseMigrator> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var existed = File.Exists(location.DatabasePath);
        if (!existed)
        {
            CreateEmptyDatabase();
        }

        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await MigrateAsync(scope.ServiceProvider.GetRequiredService<TidholdDbContext>(), existed, cancellationToken).ConfigureAwait(false);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task MigrateAsync(TidholdDbContext context, bool existed, CancellationToken cancellationToken)
    {
        var pending = (await context.Database.GetPendingMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToList();
        if (pending.Count == 0)
        {
            retention.EndUpdate();
            return;
        }

        var backup = existed ? backupWriter.Write() : null;
        if (backup is not null)
        {
            logger.LogInformation("Copied the database to {Backup} before applying {Migrations}", backup, pending);
            retention.BeginUpdate(backup);
            retention.Prune();
        }

        try
        {
            await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (SqliteException exception)
        {
            // Start-up boundary: the administrator needs the copy to restore, not only the SQLite error.
            throw new InvalidOperationException(
                $"Updating the database '{location.DatabasePath}' failed: {exception.Message}. "
                + (backup is null ? "It was new, so nothing was lost." : $"Its state before the update is in '{backup}'."),
                exception);
        }

        // Pruned first: the copy made before the first attempt is the one a return to the previous release needs.
        if (backup is not null)
        {
            retention.Prune();
        }

        retention.EndUpdate();
        logger.LogInformation("Applied the database migrations {Migrations}", pending);
    }

    private void CreateEmptyDatabase()
    {
        var builder = new SqliteConnectionStringBuilder { DataSource = location.DatabasePath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false };
        using var connection = new SqliteConnection(builder.ToString());
        connection.Open();
    }
}
