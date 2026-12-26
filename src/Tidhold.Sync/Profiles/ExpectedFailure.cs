using System.Text.Json;
using FileForge.IO;
using Microsoft.Data.Sqlite;
using Tidhold.Sync.Local;
using Tidhold.Sync.Remote;

namespace Tidhold.Sync.Profiles;

/// <summary>What a disk, a keyring, a damaged file or a server can throw. It is told to the user, and ends no program.</summary>
internal static class ExpectedFailure
{
    public static bool Is(Exception exception) => exception
        is ServerUnavailableException or SyncException or FolderUnavailableException or SecretStoreException or SqliteException
        or JsonException or IOException or InvalidDataException or UnauthorizedAccessException;
}
