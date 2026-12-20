namespace Tidhold.Server.Interface;

/// <summary>How browsers keep the files of the compiled interface.</summary>
internal sealed class InterfaceOptions
{
    public const string SectionName = "Tidhold:Interface";

    /// <summary>
    /// How long a browser keeps a file of the <c>assets</c> folder without asking again. Their names carry a hash of their
    /// content, so a new release brings new names and a long duration never serves an old interface.
    /// </summary>
    public TimeSpan AssetCacheDuration { get; init; } = TimeSpan.FromDays(365);
}
