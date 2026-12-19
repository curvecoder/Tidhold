using System.Data.Common;
using System.Net;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Tidhold.Server.Data;
using Tidhold.Server.Storage;

namespace Tidhold.Server.Tests;

/// <summary>Two requests that take the same name at once, as a scanner or two browser tabs do: the loser gets 409, never 500.</summary>
public sealed class CreationRaceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CreateFolder_WhenAFileTakesTheNameAfterTheChecks_Answers409()
    {
        var race = new FileAppearingInterceptor();
        using var factory = new TidholdServerFactory(configureServices: services =>
            services.ConfigureDbContext<TidholdDbContext>(options => options.AddInterceptors(race)));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("seed.txt", [1]);
        var home = Path.GetDirectoryName(Directory.EnumerateFiles(Path.Combine(factory.DataDirectory, "files"), "seed.txt", SearchOption.AllDirectories).Single());
        race.Arm(Path.Combine(home ?? string.Empty, "taken"));

        using var response = await ana.Api.PostAsync("/api/files/folders", new { path = "taken" }, Token);

        race.Fired.Should().BeTrue("the file must appear between the checks and the creation for this test to mean anything");
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Upload_WhenAFolderTakesTheNameOfAFileBeingReplaced_Answers409()
    {
        var race = new FolderAppearingSpaceReader();
        using var factory = new TidholdServerFactory(configureServices: services => services.Replace(ServiceDescriptor.Singleton<IFreeSpaceReader>(race)));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("seed.txt", [1]);
        var home = Path.GetDirectoryName(Directory.EnumerateFiles(Path.Combine(factory.DataDirectory, "files"), "seed.txt", SearchOption.AllDirectories).Single());
        race.Arm(Path.Combine(home ?? string.Empty, "taken"));
        using var content = new ByteArrayContent([1, 2]);

        using var response = await ana.Api.SendContentAsync(HttpMethod.Put, "/api/files/content?path=taken&overwrite=true", content, Token);

        race.Fired.Should().BeTrue("the folder must appear after the checks for this test to mean anything");
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    /// <summary>Creates a file at the armed path when the share lookup that precedes the folder creation runs.</summary>
    private sealed class FileAppearingInterceptor : DbCommandInterceptor
    {
        private string? _path;

        public bool Fired { get; private set; }

        public void Arm(string path) => _path = path;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (_path is { } path && command.CommandText.Contains("\"PublicLinks\"", StringComparison.Ordinal))
            {
                File.WriteAllBytes(path, [1]);
                _path = null;
                Fired = true;
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    /// <summary>Creates a folder at the armed path on the free-space read, which comes after the name was checked.</summary>
    private sealed class FolderAppearingSpaceReader : IFreeSpaceReader
    {
        private string? _path;

        public bool Fired { get; private set; }

        public void Arm(string path) => _path = path;

        public long? GetAvailableBytes(string directory)
        {
            if (_path is { } path)
            {
                Directory.CreateDirectory(path);
                _path = null;
                Fired = true;
            }

            return long.MaxValue / 2;
        }
    }
}
