namespace Tidhold.Server.Previews;

/// <summary>
/// The private LibreOffice profile of one conversion. Documents come from users: macros never run, and linked sections,
/// images and data are never updated, so that a document cannot pull other files or addresses into its PDF. The settings
/// are the embedded file LibreOfficeProfile.xcu.
/// </summary>
internal static class LibreOfficeProfile
{
    public static void Write(string directory)
    {
        var user = Directory.CreateDirectory(Path.Combine(directory, "user"));
        using var settings = typeof(LibreOfficeProfile).Assembly.GetManifestResourceStream("Tidhold.Server.Previews.LibreOfficeProfile.xcu")
            ?? throw new InvalidOperationException("The embedded resource LibreOfficeProfile.xcu is missing from the server assembly.");
        using var file = File.Create(Path.Combine(user.FullName, "registrymodifications.xcu"));
        settings.CopyTo(file);
    }
}
