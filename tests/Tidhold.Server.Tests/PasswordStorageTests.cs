using System.Collections.Concurrent;
using System.Net;
using AwesomeAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Tidhold.Server.Accounts;
using Tidhold.Server.Data;
using Tidhold.Server.Passwords;

namespace Tidhold.Server.Tests;

/// <summary>Stored password hashes brought to Argon2id at the next sign-in, and the bound on computations (ADR 0043).</summary>
public sealed class PasswordStorageTests
{
    private const string UserName = "alice";
    private const string LinkPassword = "correct horse";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SignIn_WhenTheStoredHashIsALegacyIdentityHash_ReplacesItWithArgon2id()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        await StoreHashAsync(factory, new PasswordHasher<TidholdUser>().HashPassword(new TidholdUser(), AccountSeeder.Password));
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.SignInAsync(UserName, AccountSeeder.Password, Token);
        var stored = (await factory.FindUserAsync(UserName)).PasswordHash;

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        stored.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public async Task SignIn_WhenTheStoredHashCostsLessThanTheSettings_ReplacesItWithTheCurrentCost()
    {
        using var factory = new TidholdServerFactory();
        await factory.CreateUserAsync(UserName);
        await StoreHashAsync(factory, PasswordHashingTests.Hasher(memoryMegabytes: 1, iterations: 1).HashPassword(new TidholdUser(), AccountSeeder.Password));
        using var session = await ApiSession.StartAsync(factory, Token);

        using var response = await session.SignInAsync(UserName, AccountSeeder.Password, Token);
        var stored = (await factory.FindUserAsync(UserName)).PasswordHash;

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        stored.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public async Task ChangePassword_WhenTheCurrentPasswordCheckReplacesALegacyHash_KeepsThisSession()
    {
        // The replacement renews the security stamp: this session must be given the new one or it ends within an interval.
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Accounts:SessionValidationInterval"] = "00:00:00" });
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        (await session.SignInAsync(UserName, AccountSeeder.Password, Token)).Dispose();
        await StoreHashAsync(factory, new PasswordHasher<TidholdUser>().HashPassword(new TidholdUser(), AccountSeeder.Password));

        using var refused = await session.PostAsync("/api/account/password", new { currentPassword = AccountSeeder.Password, newPassword = "short" }, Token);
        var state = await session.GetStateAsync(Token);
        var stored = (await factory.FindUserAsync(UserName)).PasswordHash;

        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        stored.Should().StartWith("$argon2id$", "the check is what replaced the legacy hash");
        state.GetProperty("user").GetProperty("userName").GetString().Should().Be(UserName);
    }

    [Fact]
    public async Task SignIn_WhenEveryHashComputationIsTaken_Answers503WithRetryAfterAndCountsNoFailure()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Passwords:MaximumConcurrentHashes"] = "1",
            ["Tidhold:Passwords:MaximumHashWait"] = "00:00:00.200",
        });
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        var holder = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = factory.Services.GetRequiredService<PasswordHashingGate>().RunAsync(() => holder.Task, Token);

        using var response = await session.SignInAsync(UserName, "wrong password here", Token);
        holder.SetResult(1);
        await held;
        var user = await factory.FindUserAsync(UserName);
        var log = await factory.StopAndReadSecurityLogAsync(Token);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        response.Headers.RetryAfter.Should().NotBeNull();
        response.Headers.RetryAfter.Delta.Should().Be(TimeSpan.FromSeconds(1));
        user.AccessFailedCount.Should().Be(0);
        log.Should().NotContain(line => line.Contains("event=sign-in-failed", StringComparison.Ordinal), "an overload says nothing about the password");
    }

    [Fact]
    public async Task SignIn_WhenSeveralAreAnswered503Together_WritesOneBusyWarning()
    {
        var logs = new CollectingLoggerProvider();
        using var factory = new TidholdServerFactory(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Tidhold:Passwords:MaximumConcurrentHashes"] = "1",
                ["Tidhold:Passwords:MaximumHashWait"] = "00:00:00.200",
            },
            services => services.AddSingleton<ILoggerProvider>(logs));
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        var holder = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var held = factory.Services.GetRequiredService<PasswordHashingGate>().RunAsync(() => holder.Task, Token);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            using var response = await session.SignInAsync(UserName, "wrong password here", Token);
            response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        }

        holder.SetResult(1);
        await held;

        logs.Entries.Where(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("stayed taken", StringComparison.Ordinal))
            .Should().ContainSingle();
    }

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:00:01")]
    public void Start_WhenTheBusyWarningIntervalIsNotPositive_FailsNamingIt(string interval)
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Passwords:BusyWarningInterval"] = interval });

        var start = () => factory.Services;

        start.Should().Throw<Microsoft.Extensions.Options.OptionsValidationException>().Which.Message.Should().Contain("Tidhold:Passwords:BusyWarningInterval");
    }

    [Fact]
    public async Task SignIn_WhenTheAccountIsHeldByAnotherCheck_Answers503WithinTheHashWait()
    {
        using var factory = new TidholdServerFactory(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Tidhold:Passwords:MaximumHashWait"] = "00:00:00.200",
        });
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);
        // In a burst, the sign-ins at one account queue behind each other, each one waiting for its own hash computation.
        var other = await factory.Services.GetRequiredService<CredentialCheckGate>().EnterAsync("another-client", UserName, Token);

        var signIn = session.SignInAsync(UserName, AccountSeeder.Password, Token);
        var answeredInTime = await Task.WhenAny(signIn, Task.Delay(TimeSpan.FromSeconds(5), Token)) == signIn;
        other.Dispose();
        using var response = await signIn;
        var user = await factory.FindUserAsync(UserName);

        answeredInTime.Should().BeTrue("the wait for a hash computation counts from the arrival of the request, not from its turn at the account");
        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        user.AccessFailedCount.Should().Be(0);
    }

    [Theory]
    [InlineData(UserName, AccountSeeder.Password)]
    [InlineData(UserName, "wrong password here")]
    [InlineData("nobody", AccountSeeder.Password)]
    public async Task SignIn_WhenThePasswordIsChecked_ComputesTheHashOutsideTheThreadPool(string userName, string password)
    {
        var verifiedOnPoolThread = new ConcurrentQueue<bool>();
        using var factory = new TidholdServerFactory(configureServices: services =>
        {
            services.AddSingleton<Argon2idPasswordHasher<TidholdUser>>();
            services.AddSingleton<IPasswordHasher<TidholdUser>>(provider => new ThreadRecordingHasher(provider.GetRequiredService<Argon2idPasswordHasher<TidholdUser>>(), verifiedOnPoolThread));
        });
        await factory.CreateUserAsync(UserName);
        using var session = await ApiSession.StartAsync(factory, Token);

        (await session.SignInAsync(userName, password, Token)).Dispose();

        verifiedOnPoolThread.Should().ContainSingle().Which.Should().BeFalse("the pool of a one-processor server has two threads, which two computations would take");
    }

    [Fact]
    public void DecoyPasswordHash_WhenAnUnknownUserSignsIn_SpendsTheCostOfAnArgon2idCheck()
    {
        using var factory = new TidholdServerFactory();

        var decoy = factory.Services.GetRequiredService<DecoyPasswordHash>();

        decoy.Hash.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public async Task Unlock_WhenTheLinkPasswordHashIsALegacyIdentityHash_ReplacesItWithArgon2id()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);
        var token = await ana.LinkAsync("report.pdf", password: LinkPassword);
        var legacy = new PasswordHasher<PublicLink>().HashPassword(new PublicLink(), LinkPassword);
        await UpdateLinkHashAsync(factory, legacy);
        using var visitor = PublicLinkTestClient.Visitor(factory);

        using var unlock = await visitor.UnlockAsync(token, LinkPassword);
        var stored = await ReadLinkHashAsync(factory);

        unlock.StatusCode.Should().Be(HttpStatusCode.SeeOther);
        stored.Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    [Fact]
    public async Task CreateLink_WhenAPasswordIsGiven_StoresAnArgon2idHash()
    {
        using var factory = new TidholdServerFactory();
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        await ana.UploadFileAsync("report.pdf", [1]);

        await ana.LinkAsync("report.pdf", password: LinkPassword);

        (await ReadLinkHashAsync(factory)).Should().StartWith("$argon2id$v=19$m=19456,t=2,p=1$");
    }

    private static async Task StoreHashAsync(TidholdServerFactory factory, string hash)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        await database.Users.Where(user => user.UserName == UserName).ExecuteUpdateAsync(set => set.SetProperty(user => user.PasswordHash, hash), Token);
    }

    private static async Task UpdateLinkHashAsync(TidholdServerFactory factory, string hash)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        await database.PublicLinks.ExecuteUpdateAsync(set => set.SetProperty(link => link.PasswordHash, hash), Token);
    }

    private static async Task<string?> ReadLinkHashAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
        return await database.PublicLinks.Select(link => link.PasswordHash).SingleAsync(Token);
    }

    /// <summary>Records, for each password checked, whether the check ran on a thread of the pool.</summary>
    private sealed class ThreadRecordingHasher(IPasswordHasher<TidholdUser> inner, ConcurrentQueue<bool> verifiedOnPoolThread) : IPasswordHasher<TidholdUser>
    {
        public string HashPassword(TidholdUser user, string password) => inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(TidholdUser user, string hashedPassword, string providedPassword)
        {
            verifiedOnPoolThread.Enqueue(Thread.CurrentThread.IsThreadPoolThread);
            return inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }
}
