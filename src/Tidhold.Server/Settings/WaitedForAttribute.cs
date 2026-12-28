namespace Tidhold.Server.Settings;

/// <summary>Marks a duration the server waits for with a timer, which cannot be longer than <see cref="SettingsOptions.LongestWait"/>.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class WaitedForAttribute : Attribute;
