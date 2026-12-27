namespace Tidhold.Server.Settings;

/// <summary>
/// Checks, before a value of <typeparamref name="TOptions"/> is changed in the administration, another settings class whose
/// start checks depend on it. Without it the change would be accepted, and the server would refuse its next start.
/// </summary>
internal interface IDependentSettingsCheck<in TOptions>
{
    /// <summary>Why the other class would be refused with <paramref name="candidate"/>, or null.</summary>
    string? FailureOf(TOptions candidate);
}
