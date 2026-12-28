namespace Tidhold.Server.Calendars;

/// <summary>The component names of the objects a collection holds, as iCalendar and vCard write them.</summary>
internal static class PimComponents
{
    public const string Event = "VEVENT";

    public const string Task = "VTODO";

    public const string Card = "VCARD";
}

/// <summary>What the server keeps of an object besides its text: enough to find it and to filter it by time (ADR 0045).</summary>
/// <param name="Uid">The <c>UID</c> shared by the components of the object.</param>
/// <param name="Component">One of <see cref="PimComponents"/>.</param>
/// <param name="StartTicks">Earliest time it may cover, in UTC ticks, or null when it has no known start.</param>
/// <param name="EndTicks">Latest time it may cover, in UTC ticks, or null when it has no end, such as a repeating event.</param>
internal sealed record PimObjectFacts(string Uid, string Component, long? StartTicks, long? EndTicks)
{
    /// <summary>Whether it only holds changed dates of a repeating event, without the event itself.</summary>
    public bool IsOccurrenceOnly { get; init; }
}

/// <summary>An object read from its text, or the CalDAV or CardDAV precondition it breaks.</summary>
internal sealed record PimParseResult(PimObjectFacts? Facts, string? Refusal)
{
    public static PimParseResult Refused(string precondition) => new(null, precondition);
}
