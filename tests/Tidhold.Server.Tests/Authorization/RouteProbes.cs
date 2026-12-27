using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Api;

namespace Tidhold.Server.Tests.Authorization;

/// <summary>One request aimed at a route, with ana's identifiers and paths in the places the route reads them.</summary>
internal sealed record RouteProbe(string Route, string Method, string Url, byte[]? Body, string? ContentType)
{
    public string Text => $"{Method} {Url}{(Body is null ? string.Empty : " " + Encoding.UTF8.GetString(Body))}";
}

/// <summary>A route of the server as the endpoint table declares it.</summary>
internal sealed record DeclaredRoute(string Pattern, string Method, RouteEndpoint Endpoint)
{
    public ApiScopes? Scope => Endpoint.Metadata.GetMetadata<RequiredApiScope>()?.Scope;

    public bool CookieOnly => Endpoint.Metadata.GetMetadata<CookieOnlyRoute>() is not null;

    public string Label => $"{Method} {Pattern}";
}

/// <summary>
/// Builds requests for every route of the endpoint table, so a route added later is tried without anyone writing a probe
/// for it. Each route is called once for each of ana's identifiers and each place a path can point at, and request bodies
/// are composed from the type the route accepts (<see cref="RequestBodyComposer"/>).
/// </summary>
internal static class RouteProbes
{
    // Routes not about anyone's data: the interface's pages, the catch-all that answers 404 for unknown API paths, the
    // health checks and the discovery redirects of CalDAV and CardDAV. WebDAV routes take a path, not a route value, and are
    // tried by their own test.
    private static readonly string[] OutOfScope = ["/{*path:nonfile}", "/api/{**path}", "/health/", "/.well-known/", "/dav"];

    public static IReadOnlyList<DeclaredRoute> Routes(IServiceProvider services) =>
        [.. services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(endpoint => (Endpoint: endpoint, Pattern: "/" + endpoint.RoutePattern.RawText?.TrimStart('/')))
            .Where(entry => !OutOfScope.Any(prefix => entry.Pattern.StartsWith(prefix, StringComparison.Ordinal)))
            .SelectMany(entry => (entry.Endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
                .Select(method => new DeclaredRoute(entry.Pattern, method, entry.Endpoint)))
            .OrderBy(route => route.Pattern, StringComparer.Ordinal)
            .ThenBy(route => route.Method, StringComparer.Ordinal)];

    /// <summary>Requests that point the route at what ana owns, for a caller whose own account is <paramref name="caller"/>.</summary>
    public static IEnumerable<RouteProbe> For(DeclaredRoute route, OwnerEstate estate, Guid caller)
    {
        var places = Places(estate);
        var parameters = route.Endpoint.RoutePattern.Parameters;
        var kind = route.Pattern.Contains("collections", StringComparison.Ordinal) ? "calendar" : "user";
        var seen = new HashSet<string>(StringComparer.Ordinal);

        // Every identifier is tried with every place, since a flaw may need both at once: ana's version of a file with the
        // path of a file the caller has. Probes that come out the same, on routes that use only one of them, are sent once.
        var rounds = places.Count * estate.ResourceIds.Count;
        for (var round = 0; round < rounds; round++)
        {
            var place = places[round % places.Count];
            var resource = round / places.Count;
            var person = (round + resource) % 2 == 0 ? caller : estate.Owner.UserId;
            var values = new ProbeValues(estate.ResourceIds[resource], person, place.Path, estate, kind);
            var url = Url(route, parameters, values, place, round);
            var body = Body(route, values);
            var probe = new RouteProbe(route.Label, route.Method, url, body?.Bytes, body?.ContentType);
            if (seen.Add(probe.Text))
            {
                yield return probe;
            }
        }
    }

    private static List<(Guid? Share, string Path)> Places(OwnerEstate estate) =>
    [
        (null, OwnerEstate.PrivateFile),
        (estate.ShareId, OwnerEstate.SharedFile),
        (estate.FileShareId, Path.GetFileName(OwnerEstate.PrivateFile)),
        (estate.FileShareId, OwnerEstate.SingleFile),
        (estate.FileShareId, string.Empty),
        (null, "Private"),
        (estate.ShareId, "../" + OwnerEstate.PrivateFile),
        (null, $"../{estate.HomeFolder}/{OwnerEstate.PrivateFile}"),
        (estate.ShareId, string.Empty),
        (null, $"../../{estate.HomeFolder}/{OwnerEstate.PrivateFile}"),
        (null, string.Empty),
    ];

    private static string Url(DeclaredRoute route, IReadOnlyList<RoutePatternParameterPart> parameters, ProbeValues values, (Guid? Share, string Path) place, int round)
    {
        var path = route.Pattern;
        foreach (var parameter in parameters)
        {
            var value = IsNumber(parameter)
                ? ((round % NumberedThings) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)
                : RouteValue(parameter.Name, values, round);
            var start = path.IndexOf("{", StringComparison.Ordinal);
            var end = path.IndexOf('}', start);
            path = string.Concat(path.AsSpan(0, start), value, path.AsSpan(end + 1));
        }

        var query = new List<string>();
        foreach (var name in QueryNames(route, parameters))
        {
            query.Add($"{name}={Uri.EscapeDataString(QueryValue(name, values))}");
        }

        if (place.Share is { } share && (route.Pattern.StartsWith("/api/files", StringComparison.Ordinal) || route.Pattern.StartsWith("/api/shares", StringComparison.Ordinal)))
        {
            query.Add($"share={share}");
        }

        return query.Count == 0 ? path : $"{path}?{string.Join('&', query)}";
    }

    // Numbered things, such as chat messages, are counted from 1 across the whole server: the first few are ana's.
    private const int NumberedThings = 12;

    private static bool IsNumber(RoutePatternParameterPart parameter) =>
        parameter.ParameterPolicies.Any(policy => policy.Content is "int" or "long");

    private static string RouteValue(string name, ProbeValues values, int round) => name switch
    {
        "userId" or "granteeId" => values.Person.ToString(),
        "token" => round % 2 == 0 ? values.Estate.LinkToken : values.Estate.DropToken,
        "kind" => round % 2 == 0 ? "user" : "group",
        "list" => round % 2 == 0 ? "administration" : "signed-in",
        "key" => "Tidhold:Chat:Enabled",
        "share" => values.Estate.ShareId.ToString(),
        _ => values.Resource.ToString(),
    };

    // A handler parameter of a simple type that is not a route value is read from the query string.
    private static IEnumerable<string> QueryNames(DeclaredRoute route, IReadOnlyList<RoutePatternParameterPart> parameters) =>
        route.Endpoint.Metadata.OfType<MethodInfo>().SelectMany(method => method.GetParameters())
            .Where(parameter => parameter.Name is not null && IsSimple(parameter.ParameterType)
                && !parameters.Any(part => string.Equals(part.Name, parameter.Name, StringComparison.OrdinalIgnoreCase)))
            .Select(parameter => parameter.Name ?? string.Empty)
            .Distinct(StringComparer.Ordinal);

    private static string QueryValue(string name, ProbeValues values) => name switch
    {
        "path" => values.Path,
        "overwrite" => "true",
        "before" => long.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => "MX",
    };

    private static (byte[] Bytes, string ContentType)? Body(DeclaredRoute route, ProbeValues values)
    {
        if (route.Method is "GET" or "HEAD" or "DELETE")
        {
            return null;
        }

        var type = route.Endpoint.Metadata.GetMetadata<IAcceptsMetadata>()?.RequestType;
        if (type is null)
        {
            return (Encoding.UTF8.GetBytes("MX-ATTACK"), "application/octet-stream");
        }

        var json = RequestBodyComposer.Compose(type, values)?.ToJsonString() ?? "{}";
        return (Encoding.UTF8.GetBytes(json), "application/json");
    }

    private static bool IsSimple(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying.IsPrimitive || underlying.IsEnum || underlying == typeof(string) || underlying == typeof(Guid) || underlying == typeof(DateTimeOffset);
    }
}

/// <summary>The values a probe puts in a route: one of ana's identifiers, a person (the caller or ana) and a path.</summary>
internal sealed record ProbeValues(Guid Resource, Guid Person, string Path, OwnerEstate Estate, string Kind);

/// <summary>
/// Composes a JSON body for a request type by its member names: paths point at ana's files, identifiers at ana's things or
/// at a person, passwords are the caller's own, so that a refusal comes from the right check rather than from a body the
/// route could not read.
/// </summary>
internal static class RequestBodyComposer
{
    private const int MaximumDepth = 4;

    public static JsonNode? Compose(Type type, ProbeValues values) => Value(type, "body", values, 0);

    private static JsonNode? Value(Type type, string name, ProbeValues values, int depth)
    {
        // A nullable number or flag only applies to some requests, such as the limit of a link that receives files.
        if (Nullable.GetUnderlyingType(type) is { } optional && optional != typeof(Guid) && optional != typeof(DateTimeOffset))
        {
            return null;
        }

        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (underlying == typeof(string))
        {
            return JsonValue.Create(Text(name, values));
        }

        if (underlying == typeof(Guid))
        {
            if (name.Contains("group", StringComparison.OrdinalIgnoreCase))
            {
                return JsonValue.Create(values.Estate.GroupId);
            }

            return JsonValue.Create(IsPerson(name) ? values.Person : values.Resource);
        }

        // False is the value that leaves the other members valid, such as a drop link that has a download limit.
        if (underlying == typeof(bool))
        {
            return JsonValue.Create(false);
        }

        if (underlying == typeof(TimeSpan))
        {
            return JsonValue.Create("01:00:00");
        }

        if (underlying == typeof(DateTimeOffset) || underlying == typeof(DateTime))
        {
            return JsonValue.Create(DateTimeOffset.UtcNow.AddDays(1));
        }

        if (underlying.IsEnum)
        {
            var names = Enum.GetNames(underlying);
            return JsonValue.Create(names[^1]);
        }

        if (underlying.IsPrimitive || underlying == typeof(decimal))
        {
            return JsonValue.Create(1);
        }

        if (underlying == typeof(JsonElement))
        {
            return new JsonObject();
        }

        var element = ElementType(underlying);
        if (element is not null)
        {
            // A group of ana's would be refused before anything else, so lists of groups stay empty and the people are tried.
            if (name.Contains("group", StringComparison.OrdinalIgnoreCase))
            {
                return new JsonArray();
            }

            var single = string.Equals(name, "scopes", StringComparison.OrdinalIgnoreCase)
                ? new JsonArray([.. OwnerEstate.UserScopes.Select(scope => (JsonNode?)JsonValue.Create(scope))])
                : new JsonArray(Value(element, name, values, depth + 1));
            return single;
        }

        return depth >= MaximumDepth ? null : Composite(underlying, values, depth);
    }

    private static JsonObject Composite(Type type, ProbeValues values, int depth)
    {
        var members = type.GetConstructors().OrderByDescending(constructor => constructor.GetParameters().Length).FirstOrDefault()?.GetParameters()
            .Select(parameter => (Name: parameter.Name ?? string.Empty, Type: parameter.ParameterType))
            .ToList() ?? [];
        if (members.Count == 0)
        {
            members = [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.CanWrite).Select(property => (property.Name, property.PropertyType))];
        }

        var body = new JsonObject();
        foreach (var (name, memberType) in members)
        {
            body[JsonNamingPolicy.CamelCase.ConvertName(name)] = Value(memberType, name, values, depth + 1);
        }

        return body;
    }

    private static Type? ElementType(Type type)
    {
        if (type.IsArray)
        {
            return type.GetElementType();
        }

        return type.IsGenericType && type.GetGenericArguments().Length == 1 && typeof(System.Collections.IEnumerable).IsAssignableFrom(type)
            ? type.GetGenericArguments()[0]
            : null;
    }

    private static bool IsPerson(string name) =>
        name.Contains("user", StringComparison.OrdinalIgnoreCase) || name.Contains("grantee", StringComparison.OrdinalIgnoreCase)
        || name.Contains("member", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "id", StringComparison.OrdinalIgnoreCase);

    private static string Text(string name, ProbeValues values) => name.ToLowerInvariant() switch
    {
        "path" or "from" or "folder" or "source" => values.Path,
        "to" or "destination" or "target" => "stolen.txt",
        "currentpassword" or "password" => AccountSeeder.Password,
        "newpassword" => "another correct horse battery",
        "username" => "nobody",
        "email" => string.Empty,
        "kind" => values.Kind,
        "right" => "manage",
        "scope" => "calendars",
        "language" => "en",
        "endpoint" => "https://fcm.googleapis.com/fcm/send/attack",
        "value" => "false",
        "network" or "networks" or "cidr" or "address" => "10.0.0.0/8",
        "ntfytopic" => "mx-attack-topic-0000000",
        "code" => "000000",
        "color" => "#ff0000",
        _ => "MX-ATTACK",
    };
}
