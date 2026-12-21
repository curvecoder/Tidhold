using System.Collections.Concurrent;

namespace Tidhold.Server.Hosting;

/// <summary>
/// The optional modules whose routes this process mapped at start (ADR 0002): the interface shows only those, and a module
/// switched on or off in the settings shows the change after the restart that maps its routes.
/// </summary>
internal sealed class EnabledModules
{
    private readonly ConcurrentDictionary<string, bool> _names = new(StringComparer.Ordinal);

    public IReadOnlyList<string> List() => [.. _names.Keys.Order(StringComparer.Ordinal)];

    public void Add(string name) => _names[name] = true;
}
