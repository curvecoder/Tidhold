using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Primitives;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Settings;

/// <summary>
/// Values changed in the administration, read from the database the first time a settings class is built (ADR 0024).
/// The read goes through the configuration rather than the settings classes, because building those classes is what
/// asks for these values. It logs nothing: logging reads settings of its own, and a logger here would call back into it.
/// </summary>
internal sealed class StoredSettings(IConfiguration configuration)
{
    private const int MissingTable = 1;

    private readonly ConcurrentDictionary<string, string> _changedSinceStart = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _tokenLock = new();
    private readonly SemaphoreSlim _changing = new(1, 1);
    private ConcurrentDictionary<string, string>? _values;
    private CancellationTokenSource _changes = new();

    /// <summary>True when the settings file asks to set aside every value changed in the administration.</summary>
    public bool IgnoresStored => configuration.GetSection(SettingsOptions.SectionName).Get<SettingsOptions>()?.IgnoreStored == true;

    public bool TryGet(string key, [NotNullWhen(true)] out string? value) => Values.TryGetValue(key, out value);

    public bool IsStored(string key) => Values.ContainsKey(key);

    /// <summary>True when the value changed since the server started, so a setting read only at start waits for a restart.</summary>
    public bool ChangedSinceStart(string key) => _changedSinceStart.ContainsKey(key);

    public IChangeToken Watch()
    {
        lock (_tokenLock)
        {
            return new CancellationChangeToken(_changes.Token);
        }
    }

    /// <summary>
    /// Runs one change at a time, from its checks to its end: two settings that depend on each other, each right with the other as
    /// it was, could be stored together, and the server would not start again.
    /// </summary>
    public async Task<T> ChangeAsync<T>(Func<Task<T>> change, CancellationToken cancellationToken)
    {
        await _changing.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await change().ConfigureAwait(false);
        }
        finally
        {
            _changing.Release();
        }
    }

    public async Task SaveAsync(TidholdDbContext database, string key, string value, string by, DateTimeOffset at, CancellationToken cancellationToken)
    {
        var row = await database.ServerSettings.FirstOrDefaultAsync(setting => setting.Key == key, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            database.ServerSettings.Add(new ServerSetting { Key = key, Value = value, UpdatedAt = at, UpdatedBy = by });
        }
        else
        {
            row.Value = value;
            row.UpdatedAt = at;
            row.UpdatedBy = by;
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        Values[key] = value;
        Changed(key);
    }

    public async Task RemoveAsync(TidholdDbContext database, string key, CancellationToken cancellationToken)
    {
        await database.ServerSettings.Where(setting => setting.Key == key).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        Values.TryRemove(key, out _);
        Changed(key);
    }

    private ConcurrentDictionary<string, string> Values => LazyInitializer.EnsureInitialized(ref _values, Load);

    private void Changed(string key)
    {
        _changedSinceStart[key] = key;
        CancellationTokenSource previous;
        lock (_tokenLock)
        {
            previous = _changes;
            _changes = new CancellationTokenSource();
        }

        try
        {
            previous.Cancel();
        }
        finally
        {
            previous.Dispose();
        }
    }

    private ConcurrentDictionary<string, string> Load()
    {
        var values = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (IgnoresStored)
        {
            return values;
        }

        var path = DatabasePath();
        if (!File.Exists(path))
        {
            return values;
        }

        try
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT Key, Value FROM ServerSettings";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                values[reader.GetString(0)] = reader.GetString(1);
            }
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode == MissingTable)
        {
            // The first start after the update that adds the table: nothing was changed in the administration yet, so
            // there is nothing to apply and the migration creates the table right after.
            values.Clear();
        }

        return values;
    }

    private string DatabasePath()
    {
        var storage = configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>() ?? new StorageOptions();
        var database = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();
        return Path.Combine(storage.DataDirectory, database.FileName);
    }
}
