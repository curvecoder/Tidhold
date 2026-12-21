namespace Tidhold.Server.Settings;

/// <summary>
/// Marks a settings class whose consumers read <c>Value</c> on each use: a value changed in the administration then
/// applies without a restart (ADR 0024).
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
internal sealed class AppliesAtOnceAttribute : Attribute;
