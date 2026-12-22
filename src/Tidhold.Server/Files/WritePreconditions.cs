using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace Tidhold.Server.Files;

/// <summary>
/// The <c>If-Match</c> and <c>If-None-Match</c> headers of a request that changes an entry (RFC 9110 13.1.1 and 13.1.2). A
/// client sends the tag of the version it read, and its change is refused when the entry changed since (ADR 0044).
/// </summary>
internal sealed class WritePreconditions
{
    private readonly IList<EntityTagHeaderValue>? _ifMatch;
    private readonly IList<EntityTagHeaderValue>? _ifNoneMatch;
    private readonly bool _unreadable;

    private WritePreconditions(StringValues ifMatch, StringValues ifNoneMatch)
    {
        (_ifMatch, var ifMatchRead) = Read(ifMatch);
        (_ifNoneMatch, var ifNoneMatchRead) = Read(ifNoneMatch);

        // A client that asked for a condition the server cannot read must not get an unconditional write instead.
        _unreadable = !ifMatchRead || !ifNoneMatchRead;
    }

    /// <summary>Whether the request asks for no condition, so that checking it again is not needed.</summary>
    public bool IsEmpty => _ifMatch is null && _ifNoneMatch is null && !_unreadable;

    public static WritePreconditions Of(HttpRequest request) => new(request.Headers.IfMatch, request.Headers.IfNoneMatch);

    /// <summary>Whether the entry at <paramref name="fullPath"/>, as it is now, lets the change go on.</summary>
    public bool Allow(string fullPath)
    {
        if (IsEmpty)
        {
            return true;
        }

        // A folder's tag changes with its own entries only, not with the files deeper down. Matching it would let a client
        // delete or move content it never saw, so only "*" (the folder exists) passes for a folder.
        if (_ifMatch is not null && Directory.Exists(fullPath) && !_ifMatch.Any(tag => tag.Equals(EntityTagHeaderValue.Any)))
        {
            return false;
        }

        return Allow(FileEntityTag.Find(fullPath));
    }

    /// <summary>Whether an entry whose tag is <paramref name="current"/>, or that does not exist when it is null, lets the change go on.</summary>
    public bool Allow(EntityTagHeaderValue? current)
    {
        if (IsEmpty)
        {
            return true;
        }

        if (_unreadable)
        {
            return false;
        }

        // If-Match compares strongly: a weak tag only says that two versions mean the same, not that they hold the same bytes.
        if (_ifMatch is not null && (current is null || !_ifMatch.Any(tag => Matches(tag, current, strong: true))))
        {
            return false;
        }

        return _ifNoneMatch is null || current is null || !_ifNoneMatch.Any(tag => Matches(tag, current, strong: false));
    }

    /// <summary>The answer to a change whose condition failed.</summary>
    public static IResult Refusal() =>
        TypedResults.Problem(
            "Someone changed this file after you opened it. Open it again to see their changes before you save yours.",
            statusCode: StatusCodes.Status412PreconditionFailed,
            title: "The file changed since it was read.");

    private static bool Matches(EntityTagHeaderValue tag, EntityTagHeaderValue current, bool strong) =>
        tag.Equals(EntityTagHeaderValue.Any) || tag.Compare(current, strong);

    private static (IList<EntityTagHeaderValue>? Tags, bool Readable) Read(StringValues values)
    {
        if (StringValues.IsNullOrEmpty(values))
        {
            return (null, true);
        }

        return EntityTagHeaderValue.TryParseList(values, out var tags) && tags is { Count: > 0 } ? (tags, true) : ([], false);
    }
}
