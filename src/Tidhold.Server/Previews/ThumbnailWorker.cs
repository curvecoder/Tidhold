using System.Text.Json;
using NetVips;

namespace Tidhold.Server.Previews;

/// <summary>
/// The thumbnail process (ADR 0018): the server starts its own program with <see cref="Argument"/> to decode one untrusted
/// image apart from its memory. It reads the copy of the image and the request in the folder it is given, writes the
/// thumbnail there, and answers with its exit code.
/// </summary>
internal static class ThumbnailWorker
{
    public const string Argument = "--make-thumbnail";
    public const string SourceName = "source";
    public const string RequestName = "request.json";
    public const string OutputName = "thumbnail.webp";
    public const string ErrorName = "error.txt";

    /// <summary>Written as soon as the process runs: without it, a failure is the one of the sandbox and not of the image.</summary>
    public const string StartedName = "started";

    public const int Made = 0;
    public const int Unsupported = 3;
    public const int Failed = 4;

    /// <summary>Makes the thumbnail asked in <paramref name="work"/>, writing why it could not into <see cref="ErrorName"/>.</summary>
    public static int Run(string work)
    {
        StreamWriter error;
        try
        {
            File.WriteAllBytes(Path.Combine(work, StartedName), []);
            error = new StreamWriter(Path.Combine(work, ErrorName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nowhere to say why: the exit code alone tells the server that this process could not work.
            return Failed;
        }

        using (error)
        {
            return Run(work, error);
        }
    }

    public static int Run(string work, TextWriter error)
    {
        ThumbnailRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<ThumbnailRequest>(File.ReadAllText(Path.Combine(work, RequestName)));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            error.WriteLine($"The thumbnail request could not be read: {exception.Message}");
            return Failed;
        }

        if (request is null)
        {
            error.WriteLine("The thumbnail request is empty.");
            return Failed;
        }

        // Loaders libvips marks unsafe (ImageMagick, PDF, SVG and others) are refused whatever the allow-list says. The
        // operation cache would keep a decoded image for nothing, since the process makes one thumbnail.
        NetVips.NetVips.BlockUntrusted = true;
        Cache.Max = 0;
        NetVips.NetVips.Concurrency = request.LibvipsThreads;
        try
        {
            return Make(work, request, error);
        }
        catch (VipsException exception)
        {
            error.WriteLine($"libvips could not read the image: {exception.Message}");
            return Unsupported;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"The image or the thumbnail could not be used: {exception.Message}");
            return Failed;
        }
    }

    private static int Make(string work, ThumbnailRequest request, TextWriter error)
    {
        using var stream = new FileStream(Path.Combine(work, SourceName), FileMode.Open, FileAccess.Read, FileShare.Read);
        var loader = Image.FindLoadStream(stream);
        if (loader is null || !request.Loaders.Contains(loader, StringComparer.Ordinal))
        {
            error.WriteLine($"No allowed loader reads this file (libvips would use: {loader ?? "none"}).");
            return Unsupported;
        }

        stream.Position = 0;
        using (var header = Image.NewFromStream(stream, access: Enums.Access.Sequential, failOn: Enums.FailOn.Error))
        {
            if ((long)header.Width * header.Height > request.MaximumPixels)
            {
                error.WriteLine($"The image has {header.Width} x {header.Height} pixels, more than Tidhold:Thumbnails:MaximumPixels.");
                return Unsupported;
            }
        }

        stream.Position = 0;
        using var thumbnail = Image.ThumbnailStream(stream, request.Size, height: request.Size, size: Enums.Size.Down, failOn: Enums.FailOn.Error);
        thumbnail.WriteToFile($"{Path.Combine(work, OutputName)}[Q={request.Quality},keep=none]");
        return Made;
    }
}

/// <summary>What the server asks the thumbnail process to make, from the settings of <see cref="ThumbnailsOptions"/>.</summary>
internal sealed record ThumbnailRequest(int Size, int Quality, long MaximumPixels, IReadOnlyList<string> Loaders, int LibvipsThreads);
