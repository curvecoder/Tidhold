using System.Text.Json;

namespace Tidhold.Server.Tests;

/// <summary>
/// Compares the published OpenAPI document of <c>/api/v1</c> with the one the server makes, and lists what would break a
/// client written against the published one: a route, method, parameter, answer or field gone, a field of another type, or
/// a new required input. What is only added passes (ADR 0041).
/// </summary>
internal static class OpenApiCompatibility
{
    private const string RefKeyword = "$ref";

    public static List<string> Breaks(JsonElement published, JsonElement current)
    {
        var breaks = new List<string>();
        foreach (var path in Properties(published, "paths"))
        {
            if (Child(current, "paths", path.Name) is not { } currentPath)
            {
                breaks.Add($"The route {path.Name} is gone.");
                continue;
            }

            foreach (var operation in path.Value.EnumerateObject())
            {
                var where = $"{operation.Name} {path.Name}";
                if (Child(currentPath, operation.Name) is { } currentOperation)
                {
                    CompareOperation(where, operation.Value, currentOperation, breaks);
                }
                else
                {
                    breaks.Add($"The method {where} is gone.");
                }
            }
        }

        foreach (var schema in Properties(published, "components", "schemas"))
        {
            if (Child(current, "components", "schemas", schema.Name) is { } currentSchema)
            {
                CompareSchema(schema.Name, schema.Value, currentSchema, isInput: false, breaks);
            }
            else
            {
                breaks.Add($"The schema {schema.Name} is gone.");
            }
        }

        return breaks;
    }

    private static void CompareOperation(string where, JsonElement published, JsonElement current, List<string> breaks)
    {
        var currentParameters = Items(current, "parameters").ToList();
        foreach (var parameter in Items(published, "parameters"))
        {
            var match = currentParameters.Find(candidate => SameParameter(candidate, parameter));
            if (match.ValueKind == JsonValueKind.Undefined)
            {
                breaks.Add($"The parameter {Text(parameter, "name")} of {where} is gone.");
            }
            else if (Child(parameter, "schema") is { } schema && Child(match, "schema") is { } matchSchema)
            {
                CompareSchema($"parameter {Text(parameter, "name")} of {where}", schema, matchSchema, isInput: true, breaks);
            }
        }

        foreach (var parameter in currentParameters.Where(candidate => IsTrue(candidate, "required") && !Items(published, "parameters").Any(old => SameParameter(old, candidate))))
        {
            breaks.Add($"{where} requires the new parameter {Text(parameter, "name")}.");
        }

        if (Child(published, "requestBody") is { } body && Child(current, "requestBody") is { } currentBody)
        {
            CompareContent($"the body of {where}", body, currentBody, isInput: true, breaks);
        }

        foreach (var response in Properties(published, "responses"))
        {
            if (Child(current, "responses", response.Name) is { } currentResponse)
            {
                CompareContent($"the answer {response.Name} of {where}", response.Value, currentResponse, isInput: false, breaks);
            }
            else
            {
                breaks.Add($"The answer {response.Name} of {where} is gone.");
            }
        }
    }

    private static void CompareContent(string where, JsonElement published, JsonElement current, bool isInput, List<string> breaks)
    {
        foreach (var media in Properties(published, "content"))
        {
            if (Child(current, "content", media.Name) is not { } currentMedia)
            {
                breaks.Add($"{where} is no longer sent as {media.Name}.");
            }
            else if (Child(media.Value, "schema") is { } schema && Child(currentMedia, "schema") is { } currentSchema)
            {
                CompareSchema(where, schema, currentSchema, isInput, breaks);
            }
        }
    }

    private static void CompareSchema(string where, JsonElement published, JsonElement current, bool isInput, List<string> breaks)
    {
        foreach (var keyword in new[] { RefKeyword, "type", "format" })
        {
            // Serialized again rather than read raw, so that the indentation of the published copy does not count.
            var before = Compact(Child(published, keyword));
            if (before is not null && !string.Equals(before, Compact(Child(current, keyword)), StringComparison.Ordinal))
            {
                breaks.Add($"{where} changed its {keyword} from {before}.");
                return;
            }
        }

        foreach (var property in Properties(published, "properties"))
        {
            if (Child(current, "properties", property.Name) is { } currentProperty)
            {
                CompareSchema($"{where}.{property.Name}", property.Value, currentProperty, isInput, breaks);
            }
            else
            {
                breaks.Add($"The field {where}.{property.Name} is gone.");
            }
        }

        if (Child(published, "items") is { } items && Child(current, "items") is { } currentItems)
        {
            CompareSchema($"{where}[]", items, currentItems, isInput, breaks);
        }

        if (!isInput)
        {
            return;
        }

        var required = Items(published, "required").Select(name => name.GetString()).ToHashSet(StringComparer.Ordinal);
        foreach (var name in Items(current, "required").Select(name => name.GetString()).Where(name => !required.Contains(name)))
        {
            breaks.Add($"{where} requires the new field {name}.");
        }
    }

    private static string? Compact(JsonElement? element) => element is { } value ? JsonSerializer.Serialize(value) : null;

    private static bool SameParameter(JsonElement first, JsonElement second) =>
        string.Equals(Text(first, "name"), Text(second, "name"), StringComparison.Ordinal) && string.Equals(Text(first, "in"), Text(second, "in"), StringComparison.Ordinal);

    private static bool IsTrue(JsonElement element, string name) => Child(element, name) is { ValueKind: JsonValueKind.True };

    private static string? Text(JsonElement element, string name) => Child(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static JsonElement? Child(JsonElement element, params string[] names)
    {
        var current = element;
        foreach (var name in names)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out current))
            {
                return null;
            }
        }

        return current;
    }

    private static IEnumerable<JsonProperty> Properties(JsonElement element, params string[] names) =>
        Child(element, names) is { ValueKind: JsonValueKind.Object } found ? found.EnumerateObject() : [];

    private static IEnumerable<JsonElement> Items(JsonElement element, string name) =>
        Child(element, name) is { ValueKind: JsonValueKind.Array } found ? found.EnumerateArray() : [];
}
