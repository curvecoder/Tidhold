using AwesomeAssertions;
using Tidhold.Sync.Profiles;

namespace Tidhold.Sync.Tests;

/// <summary>What a link remembers of the files the user wants to hear no more of (ADR 0070).</summary>
public sealed class IgnoredProblemTests : IDisposable
{
    private readonly DirectoryInfo _place = Directory.CreateTempSubdirectory("tidhold-ignored-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string ProfileFile => Path.Combine(_place.FullName, "main.json");

    public void Dispose() => _place.Delete(recursive: true);

    [Fact]
    public async Task Update_WhenARoundAndTheUserChangeTheLinkTogether_KeepsBoth()
    {
        await NewProfile().SaveAsync(ProfileFile, Token);

        await Task.WhenAll(Enumerable.Range(0, 40).Select(number => number % 2 == 0
            ? SyncProfile.UpdateAsync(ProfileFile, profile => profile with { Ignored = [.. profile.Ignored, new IgnoredProblem($"{number}.txt", "Link")] }, Token)
            : SyncProfile.UpdateAsync(ProfileFile, profile => profile with { ExcludedFolders = [.. profile.ExcludedFolders, $"folder {number}"] }, Token)));

        var kept = await SyncProfile.LoadAsync(ProfileFile, Token);
        (kept?.Ignored ?? []).Should().HaveCount(20);
        (kept?.ExcludedFolders ?? []).Should().HaveCount(20);
    }

    [Fact]
    public async Task Load_WhenAnotherVersionKnowsAnotherReason_StillReadsTheLink()
    {
        await (NewProfile() with { Ignored = [new IgnoredProblem("a.txt", "AReasonOfTomorrow")] }).SaveAsync(ProfileFile, Token);

        var kept = await SyncProfile.LoadAsync(ProfileFile, Token);

        (kept?.Ignored ?? []).Should().ContainSingle();
    }

    private SyncProfile NewProfile() => new(new UriBuilder(Uri.UriSchemeHttps, "cloud.example.org").Uri, "ana", _place.FullName, "PC");
}
