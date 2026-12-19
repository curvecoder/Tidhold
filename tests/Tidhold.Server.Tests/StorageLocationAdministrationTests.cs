using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Files;

namespace Tidhold.Server.Tests;

public sealed class StorageLocationAdministrationTests
{
    private const string Route = "/api/admin/storage-locations";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_WhenNoLocationWasDeclared_ShowsTheDefaultLocationInTheDataDirectory()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        var location = (await ListAsync(administrator)).Single();

        location.GetProperty("name").GetString().Should().Be("Default");
        location.GetProperty("rootPath").GetString().Should().Be(Path.Combine(factory.DataDirectory, "files"));
        location.GetProperty("isDefault").GetBoolean().Should().BeTrue();
        location.GetProperty("available").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Add_WhenTheFolderExistsAndIsWritable_ListsTheLocation()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var folder = Directory.CreateTempSubdirectory("tidhold-location-").FullName;

        using var response = await administrator.PostAsync(Route, new { name = "Big disk", rootPath = folder }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ListAsync(administrator)).Select(entry => entry.GetProperty("name").GetString()).Should().Contain("Big disk");
        Directory.Delete(folder, recursive: true);
    }

    [Theory]
    [InlineData("relative/folder")]
    [InlineData("")]
    public async Task Add_WhenThePathIsNotAbsolute_Answers400(string rootPath)
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync(Route, new { name = "Disk", rootPath }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Add_WhenTheFolderDoesNotExist_Answers400()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync(Route, new { name = "Disk", rootPath = Path.Combine(factory.DataDirectory, "missing") }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Add_WhenTheFolderIsInsideAnotherLocation_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        await ListAsync(administrator);
        var inside = Directory.CreateDirectory(Path.Combine(factory.DataDirectory, "files", "nested")).FullName;

        using var response = await administrator.PostAsync(Route, new { name = "Nested", rootPath = inside }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Add_WhenTheFolderContainsTheDataDirectory_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync(Route, new { name = "Parent", rootPath = Path.GetDirectoryName(factory.DataDirectory) }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Add_WhenTheFolderIsThePreviewCache_Answers409()
    {
        var cache = Directory.CreateTempSubdirectory("tidhold-cache-");
        try
        {
            using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Previews:CacheDirectory"] = cache.FullName });
            using var administrator = await AdministratorSession.StartAsync(factory, Token);

            using var response = await administrator.PostAsync(Route, new { name = "Cache", rootPath = cache.FullName }, Token);

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        finally
        {
            cache.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Add_WhenTheFolderIsTheRootOfTheDisk_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);

        using var response = await administrator.PostAsync(Route, new { name = "Whole disk", rootPath = Path.GetPathRoot(factory.DataDirectory) }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Add_WhenTheFolderHoldsTheApplication_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var contentRoot = factory.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>().ContentRootPath;

        using var response = await administrator.PostAsync(Route, new { name = "App", rootPath = contentRoot }, Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task MakeDefault_WhenAnotherLocationIsChosen_PutsNewHomesThereAndKeepsTheOldOnes()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var anaId = await factory.CreateUserAsync("ana");
        var anaHome = await HomeOfAsync(factory, anaId);
        var folder = Directory.CreateTempSubdirectory("tidhold-location-").FullName;
        var id = await AddAsync(administrator, "Big disk", folder);

        using var response = await administrator.PostAsync($"{Route}/{id}/default", body: null, Token);
        var bobHome = await HomeOfAsync(factory, await factory.CreateUserAsync("bob"));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        bobHome.Should().StartWith(folder);
        (await HomeOfAsync(factory, anaId)).Should().Be(anaHome);
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task Remove_WhenTheLocationHoldsHomes_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var folder = Directory.CreateTempSubdirectory("tidhold-location-").FullName;
        var id = await AddAsync(administrator, "Big disk", folder);
        (await administrator.PostAsync($"{Route}/{id}/default", body: null, Token)).Dispose();
        await HomeOfAsync(factory, await factory.CreateUserAsync("bob"));
        var defaultId = (await ListAsync(administrator)).Single(entry => entry.GetProperty("name").ValueEquals("Default")).GetProperty("id").GetGuid();
        (await administrator.PostAsync($"{Route}/{defaultId}/default", body: null, Token)).Dispose();

        using var response = await administrator.DeleteAsync($"{Route}/{id}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task Remove_WhenTheLocationIsTheDefault_Answers409()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var defaultId = (await ListAsync(administrator)).Single().GetProperty("id").GetGuid();

        using var response = await administrator.DeleteAsync($"{Route}/{defaultId}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Remove_WhenTheLocationIsUnused_RemovesItFromTheList()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var folder = Directory.CreateTempSubdirectory("tidhold-location-").FullName;
        var id = await AddAsync(administrator, "Spare", folder);

        using var response = await administrator.DeleteAsync($"{Route}/{id}", Token);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await ListAsync(administrator)).Should().ContainSingle();
        Directory.Exists(folder).Should().BeTrue("removing a location from the list never deletes its folder");
        Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public async Task List_WhenTheFolderIsGone_ShowsTheLocationUnavailable()
    {
        using var factory = new TidholdServerFactory();
        using var administrator = await AdministratorSession.StartAsync(factory, Token);
        var folder = Directory.CreateTempSubdirectory("tidhold-location-").FullName;
        await AddAsync(administrator, "Usb disk", folder);
        Directory.Delete(folder, recursive: true);

        var location = (await ListAsync(administrator)).Single(entry => entry.GetProperty("name").ValueEquals("Usb disk"));

        location.GetProperty("available").GetBoolean().Should().BeFalse();
    }

    private static async Task<JsonElement[]> ListAsync(ApiSession administrator)
    {
        using var response = await administrator.Client.GetAsync(new Uri(Route, UriKind.Relative), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return [.. (await response.ReadJsonAsync(Token)).EnumerateArray()];
    }

    private static async Task<Guid> AddAsync(ApiSession administrator, string name, string folder)
    {
        using var response = await administrator.PostAsync(Route, new { name, rootPath = folder }, Token);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.ReadJsonAsync(Token)).GetProperty("id").GetGuid();
    }

    private static async Task<string> HomeOfAsync(TidholdServerFactory factory, Guid userId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var decision = await scope.ServiceProvider.GetRequiredService<FileAccessPolicy>().AuthorizeAsync(userId, FileSpace.Home, RelativePath.Root, SpaceAccess.Read, Token);
        return decision.Grant?.FullPath ?? throw new InvalidOperationException($"No home: {decision.Refusal}.");
    }
}
