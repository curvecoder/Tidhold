namespace Tidhold.Server.Files;

/// <summary>A storage location as the administration lists it.</summary>
/// <param name="Id">Identifier of the location.</param>
/// <param name="Name">Name shown to administrators.</param>
/// <param name="RootPath">Folder on the server.</param>
/// <param name="IsDefault">Whether new homes go there.</param>
/// <param name="Available">Whether the folder can be reached now.</param>
/// <param name="HomeCount">Number of users whose home is there.</param>
internal sealed record StorageLocationSummary(Guid Id, string Name, string RootPath, bool IsDefault, bool Available, int HomeCount);

/// <summary>A folder an administrator declares as a storage location.</summary>
/// <param name="Name">Name shown to administrators.</param>
/// <param name="RootPath">Absolute path of an existing, writable folder on the server.</param>
internal sealed record StorageLocationRequest(string? Name, string? RootPath);

/// <summary>The identifier of a created storage location.</summary>
/// <param name="Id">Identifier of the location.</param>
internal sealed record StorageLocationCreated(Guid Id);
