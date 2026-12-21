namespace Tidhold.Server.Settings;

/// <summary>
/// Marks a setting of an <see cref="AppliesAtOnceAttribute"/> class that is still read once at start, such as the
/// interval of a timer: a change waits for the next restart.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
internal sealed class ReadAtStartAttribute : Attribute;
