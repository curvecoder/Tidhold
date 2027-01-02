using System.Text.Json;
using System.Text.Json.Nodes;
using FileForge.IO;

namespace Tidhold.Sync.Profiles;

/// <summary>Writes the settings the user changes in the window, and leaves the others of the file as they are.</summary>
internal static class UserSettings
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // As the loader reads the file: whatever the case of the names, and with comments, which the first change removes.
    private static readonly JsonNodeOptions AnyCase = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public static Task SetAsync(string file, string name, JsonNode value, CancellationToken cancellationToken) => SetAsync(file, [(name, value)], cancellationToken);

    /// <summary>Writes several at once: all of them, or none.</summary>
    public static async Task SetAsync(string file, IReadOnlyList<(string Name, JsonNode Value)> values, CancellationToken cancellationToken)
    {
        var root = File.Exists(file) ? JsonNode.Parse(await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false), AnyCase, Lenient) as JsonObject : null;
        root ??= [];
        if (root[SettingsLoader.Section] is not JsonObject section)
        {
            section = [];
            root[SettingsLoader.Section] = section;
        }

        foreach (var (name, value) in values)
        {
            section[name] = value;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(file) ?? string.Empty);
        await AtomicFileWriter.WriteAllTextAsync(file, root.ToJsonString(Indented), cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
