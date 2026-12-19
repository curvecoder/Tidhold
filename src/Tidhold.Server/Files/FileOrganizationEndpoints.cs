namespace Tidhold.Server.Files;

/// <summary>Moving, renaming and deleting files and folders in the signed-in user's home.</summary>
internal static class FileOrganizationEndpoints
{
    // Category of the log lines; a static class cannot be the type argument of ILogger<T>.
    private const string LogCategory = "Tidhold.Server.Files.FileOrganization";

    public static async Task<IResult> MoveAsync(HttpContext context, MoveRequest request, FileRequestResolver resolver, ILoggerFactory loggers)
    {
        var (source, sourcePath, sourceFailure) = await resolver.ResolveAsync(context, request.From).ConfigureAwait(false);
        if (source is null)
        {
            return sourceFailure ?? TypedResults.NotFound();
        }

        var (target, targetPath, targetFailure) = await resolver.ResolveAsync(context, request.To).ConfigureAwait(false);
        if (target is null)
        {
            return targetFailure ?? TypedResults.NotFound();
        }

        if (sourcePath.IsRoot || targetPath.IsRoot)
        {
            return Conflict("Your home itself cannot be moved or replaced.");
        }

        var isFolder = Directory.Exists(source.FullPath);
        if (!isFolder && !File.Exists(source.FullPath))
        {
            return NotFound("This file or folder does not exist.");
        }

        var refusal = CheckTarget(source.FullPath, target.FullPath, isFolder);
        if (refusal is not null)
        {
            return refusal;
        }

        try
        {
            if (isFolder)
            {
                Directory.Move(source.FullPath, target.FullPath);
            }
            else
            {
                File.Move(source.FullPath, target.FullPath, overwrite: false);
            }
        }
        catch (IOException) when (Exists(target.FullPath) && Exists(source.FullPath))
        {
            // Another request took the name between the check and the move; nothing was moved.
            return Conflict("A file or folder with this name was created meanwhile.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A file held open or a permission the server lacks; a move is one rename, so nothing was moved.
            loggers.CreateLogger(LogCategory).LogWarning(exception, "Moving {Source} to {Target} failed", sourcePath, targetPath);
            return Conflict("The file system refused the move. A file may be open in another program; try again later.");
        }

        FileSystemInfo moved = isFolder ? new DirectoryInfo(target.FullPath) : new FileInfo(target.FullPath);
        return TypedResults.Ok(FileEntry.Of(moved));
    }

    public static async Task<IResult> DeleteAsync(HttpContext context, string? path, FileRequestResolver resolver, ILoggerFactory loggers)
    {
        var (grant, relative, failure) = await resolver.ResolveAsync(context, path).ConfigureAwait(false);
        if (grant is null)
        {
            return failure ?? TypedResults.NotFound();
        }

        if (relative.IsRoot)
        {
            return Conflict("Your home itself cannot be deleted.");
        }

        if (!Exists(grant.FullPath))
        {
            return NotFound("This file or folder does not exist.");
        }

        try
        {
            Delete(grant.FullPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder is deleted item by item: when one item is refused, the items before it are gone already.
            loggers.CreateLogger(LogCategory).LogWarning(exception, "Deleting {Path} failed", relative);
            return Conflict("The file system refused the delete. Part of the folder may have been deleted already; a file may be open in another program.");
        }

        return TypedResults.NoContent();
    }

    private static void Delete(string fullPath)
    {
        if (Directory.Exists(fullPath))
        {
            // A recursive delete removes links found inside without following them, so nothing outside the home goes.
            Directory.Delete(fullPath, recursive: true);
            return;
        }

        File.Delete(fullPath);
    }

    private static IResult? CheckTarget(string source, string target, bool isFolder)
    {
        if (!Directory.Exists(Path.GetDirectoryName(target)))
        {
            return NotFound("The destination folder does not exist.");
        }

        if (isFolder && target.StartsWith(source + Path.DirectorySeparatorChar, PathComparison))
        {
            return Conflict("A folder cannot be moved into itself.");
        }

        return Exists(target) && !IsSameEntry(source, target) ? Conflict("A file or folder with this name exists already.") : null;
    }

    // Windows file systems ignore case: there "Photos" and "PHOTOS" are one folder, and "report.txt" to "Report.txt" is a rename.
    private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool IsSameEntry(string source, string target) =>
        OperatingSystem.IsWindows() && string.Equals(source, target, StringComparison.OrdinalIgnoreCase);

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static IResult NotFound(string title) => TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: title);

    private static IResult Conflict(string detail) =>
        TypedResults.Problem(detail, statusCode: StatusCodes.Status409Conflict, title: "This change cannot be made.");
}
