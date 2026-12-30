using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tidhold.Server.Data;
using Tidhold.Server.Push;

namespace Tidhold.Server.Tests;

public sealed class PushTests
{
    private const string Endpoint = "https://fcm.googleapis.com/fcm/send/device-of-bob";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task AddDevice_WhenTheServerHasNoSubject_AnswersConflict()
    {
        using var factory = new TidholdServerFactory();
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);

        using var response = await bob.Api.PostAsync("/api/push/devices", device.Request("Phone"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await bob.GetJsonAsync("/api/push")).GetProperty("available").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Get_WhenTheServerHasASubject_GivesTheSameServerKeyEachTime()
    {
        using var factory = PushFactory(new PushRecorder(HttpStatusCode.Created));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");

        var first = await bob.GetJsonAsync("/api/push");
        var second = await bob.GetJsonAsync("/api/push");

        first.GetProperty("available").GetBoolean().Should().BeTrue();
        var key = first.GetProperty("publicKey").GetString();
        Base64Url.DecodeFromChars(key).Should().HaveCount(65);
        second.GetProperty("publicKey").GetString().Should().Be(key);
        first.GetProperty("kinds").GetProperty("messages").GetBoolean().Should().BeTrue();
    }

    [Theory]
    [InlineData("https://push.attacker.example/fcm/send/abc")]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc")]
    [InlineData("https://192.168.1.1/x")]
    public async Task AddDevice_WithAnAddressOutsideThePushServices_AnswersValidationProblem(string endpoint)
    {
        using var factory = PushFactory(new PushRecorder(HttpStatusCode.Created));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(endpoint);

        using var response = await bob.Api.PostAsync("/api/push/devices", device.Request("Phone"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await DevicesAsync(factory)).Should().BeEmpty();
    }

    [Fact]
    public async Task RemoveDevice_OfAnotherAccount_AnswersNotFoundAndKeepsIt()
    {
        using var factory = PushFactory(new PushRecorder(HttpStatusCode.Created));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        var id = await AddDeviceAsync(bob, device, "Bob's phone");

        using var theirs = await ana.Api.DeleteAsync($"/api/push/devices/{id}", Token);
        using var mine = await bob.Api.DeleteAsync($"/api/push/devices/{id}", Token);

        theirs.StatusCode.Should().Be(HttpStatusCode.NotFound);
        mine.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await DevicesAsync(factory)).Should().BeEmpty();
    }

    [Fact]
    public async Task AddDevice_TwiceAtOnceFromTheSameBrowser_KeepsItOnceWithoutAnError()
    {
        using var factory = PushFactory(new PushRecorder(HttpStatusCode.Created));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);

        var statuses = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            using var response = await bob.Api.PostAsync("/api/push/devices", device.Request("Phone"), Token);
            return response.IsSuccessStatusCode;
        }));

        statuses.Should().AllBeEquivalentTo(true);
        (await DevicesAsync(factory)).Should().ContainSingle();
    }

    [Fact]
    public async Task AddDevice_PastTheMostDevicesAllowed_ForgetsTheOldest()
    {
        using var factory = PushFactory(new PushRecorder(HttpStatusCode.Created), ("Tidhold:Push:MaximumDevicesPerUser", "2"));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var first = new TestDevice(Endpoint + "-1");
        using var second = new TestDevice(Endpoint + "-2");
        using var third = new TestDevice(Endpoint + "-3");

        await AddDeviceAsync(bob, first, "Old phone");
        await AddDeviceAsync(bob, second, "Laptop");
        await AddDeviceAsync(bob, third, "New phone");

        (await DevicesAsync(factory)).Select(device => device.DeviceName).Should().BeEquivalentTo("Laptop", "New phone");
    }

    [Fact]
    public async Task Share_WithAnAccountThatHasADevice_SendsItAnEncryptedSignedNotification()
    {
        var push = new PushRecorder(HttpStatusCode.Created);
        using var factory = PushFactory(push);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");
        await ana.CreateFolderAsync("Holidays");

        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();

        var sent = await push.WaitForAsync(1);
        sent[0].Uri.Should().Be(new Uri(Endpoint));
        sent[0].Headers["Content-Encoding"].Should().Be("aes128gcm");
        sent[0].Headers["Authorization"].Should().StartWith("vapid t=");
        sent[0].Headers["TTL"].Should().Be("86400");
        var payload = device.Read(sent[0].Body);
        payload.GetProperty("body").GetString().Should().Be("ana shared Holidays with you.");
        payload.GetProperty("url").GetString().Should().Be("/#/activity");
    }

    [Fact]
    public async Task Share_WhenTheAccountTurnedSharesOff_SendsNothing()
    {
        var push = new PushRecorder(HttpStatusCode.Created);
        using var factory = PushFactory(push);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");
        (await bob.Api.PutAsync("/api/push/kinds", new { messages = true, shares = false, drops = true }, Token)).Dispose();
        await ana.CreateFolderAsync("Holidays");

        (await ana.GrantAsync(await ana.ShareAsync("Holidays"), "user", bob.UserId, "read")).Dispose();
        using (var test = await bob.Api.PostAsync("/api/push/test", null, Token))
        {
            test.StatusCode.Should().Be(HttpStatusCode.Accepted);
        }

        // The test notice goes through the same queue after the share's: once it arrived, the share's would have too.
        var sent = await push.WaitForAsync(1);
        sent.Should().ContainSingle();
        device.Read(sent[0].Body).GetProperty("tag").GetString().Should().Be("test");
    }

    [Fact]
    public async Task SendMessage_ToAMemberWithoutAnOpenPage_SendsThemTheMessage()
    {
        var push = new PushRecorder(HttpStatusCode.Created);
        using var factory = PushFactory(push);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");
        var conversation = await ana.CreateConversationAsync([bob.UserId]);

        await ana.SendMessageAsync(conversation, "Are you coming on Sunday?");

        var payload = device.Read((await push.WaitForAsync(1))[0].Body);
        payload.GetProperty("title").GetString().Should().Be("Message from ana");
        payload.GetProperty("body").GetString().Should().Be("Are you coming on Sunday?");
        payload.GetProperty("tag").GetString().Should().Be($"chat-{conversation:N}");
    }

    [Fact]
    public async Task SendMessage_ToAMemberWhoChoseFrench_WritesTheNotificationInFrench()
    {
        var push = new PushRecorder(HttpStatusCode.Created);
        using var factory = PushFactory(push, ("Tidhold:Push:MessagePreviewLength", "0"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var database = scope.ServiceProvider.GetRequiredService<TidholdDbContext>();
            await database.Users.Where(user => user.Id == bob.UserId).ExecuteUpdateAsync(update => update.SetProperty(user => user.Language, "fr"), Token);
        }

        var conversation = await ana.CreateConversationAsync([bob.UserId]);
        await ana.SendMessageAsync(conversation, "Hello");

        var payload = device.Read((await push.WaitForAsync(1))[0].Body);
        payload.GetProperty("title").GetString().Should().Be("Message de ana");
        payload.GetProperty("body").GetString().Should().Be("Ouvrez Tidhold pour le lire.");
    }

    [Fact]
    public async Task SendMessage_WhenPreviewsAreOff_SendsWhoWroteButNotTheText()
    {
        var push = new PushRecorder(HttpStatusCode.Created);
        using var factory = PushFactory(push, ("Tidhold:Push:MessagePreviewLength", "0"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");
        var conversation = await ana.CreateConversationAsync([bob.UserId]);

        await ana.SendMessageAsync(conversation, "The code of the gate is 4521");

        var body = device.Read((await push.WaitForAsync(1))[0].Body).GetProperty("body").GetString();
        body.Should().NotContain("4521");
    }

    [Fact]
    public async Task SendMessage_ToAMemberWhoseOnlyPageIsHidden_StillSendsItToTheirDevice()
    {
        var push = new PushRecorder(HttpStatusCode.Created);
        using var factory = PushFactory(push);
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");
        var conversation = await ana.CreateConversationAsync([bob.UserId]);

        // A tab left behind on a computer keeps its stream but gives no sign of life.
        using var stream = await bob.Api.Client.GetAsync(new Uri("/api/chat/events", UriKind.Relative), HttpCompletionOption.ResponseHeadersRead, Token);
        await ana.SendMessageAsync(conversation, "First");
        await push.WaitForAsync(1);
        (await bob.Api.PostAsync("/api/chat/heartbeat", null, Token)).EnsureSuccessStatusCode();
        await ana.SendMessageAsync(conversation, "Seen on the page");
        (await bob.Api.PostAsync("/api/push/test", null, Token)).Dispose();

        var bodies = (await push.WaitForAsync(2)).Select(sent => device.Read(sent.Body).GetProperty("body").GetString()).ToList();
        bodies[0].Should().Be("First");
        bodies.Should().NotContain("Seen on the page");
    }

    [Fact]
    public async Task Send_WhenThePushServiceFailsForAWhile_KeepsTheDevice()
    {
        var push = new PushRecorder(HttpStatusCode.ServiceUnavailable);
        using var factory = PushFactory(push, ("Tidhold:Push:MaximumFailures", "2"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");
        var conversation = await ana.CreateConversationAsync([bob.UserId]);

        for (var message = 1; message <= 4; message++)
        {
            await ana.SendMessageAsync(conversation, "Hello");
            await push.WaitForAsync(message);
        }

        (await DevicesAsync(factory)).Should().ContainSingle();
    }

    [Fact]
    public async Task Send_WhenThePushServiceAnswersGone_ForgetsTheDevice()
    {
        var push = new PushRecorder(HttpStatusCode.Gone);
        using var factory = PushFactory(push);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");

        (await bob.Api.PostAsync("/api/push/test", null, Token)).Dispose();

        await push.WaitForAsync(1);
        await WaitUntilAsync(async () => (await DevicesAsync(factory)).Count == 0);
    }

    [Fact]
    public async Task Send_AfterTheAccountSignedOutEverywhere_ForgetsItsDevicesAndSendsNothing()
    {
        var push = new PushRecorder(HttpStatusCode.Created);
        using var factory = PushFactory(push);
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<TidholdUser>>();
            var user = await users.FindByIdAsync(bob.UserId.ToString());
            (await users.UpdateSecurityStampAsync(user ?? throw new InvalidOperationException("bob was not created."))).Succeeded.Should().BeTrue();
        }

        await DeliverAsync(factory, new PushNotice(bob.UserId, PushKinds.Messages, "New message", "The code of the gate is 4521", TranslateBody: false, "/#/chat", "chat"));

        push.Count.Should().Be(0);
        (await DevicesAsync(factory)).Should().BeEmpty();
    }

    [Fact]
    public async Task SendTest_TwiceInARow_RefusesTheSecond()
    {
        using var factory = PushFactory(new PushRecorder(HttpStatusCode.Created));
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var device = new TestDevice(Endpoint);
        await AddDeviceAsync(bob, device, "Phone");

        using var first = await bob.Api.PostAsync("/api/push/test", null, Token);
        using var second = await bob.Api.PostAsync("/api/push/test", null, Token);

        first.StatusCode.Should().Be(HttpStatusCode.Accepted);
        second.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task AddDevice_WithTheAddressOfAnotherAccountsDeviceButOtherKeys_LeavesItToItsOwner()
    {
        using var factory = PushFactory(new PushRecorder(HttpStatusCode.Created));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var anasPhone = new TestDevice(Endpoint);
        using var bobsKeys = new TestDevice(Endpoint);
        await AddDeviceAsync(ana, anasPhone, "Ana's phone");

        using var response = await bob.Api.PostAsync("/api/push/devices", bobsKeys.Request("Stolen"), Token);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await DevicesAsync(factory)).Should().ContainSingle().Which.UserId.Should().Be(ana.UserId);
    }

    [Fact]
    public async Task AddDevice_WhenTheSameBrowserSignsInAsAnotherAccountAtItsLimit_KeepsTheDeviceItJustTurnedOn()
    {
        using var factory = PushFactory(new PushRecorder(HttpStatusCode.Created), ("Tidhold:Push:MaximumDevicesPerUser", "1"));
        using var ana = await ShareTestSession.SignInAsync(factory, "ana");
        using var bob = await ShareTestSession.SignInAsync(factory, "bob");
        using var sharedComputer = new TestDevice(Endpoint);
        using var bobsPhone = new TestDevice(Endpoint + "-phone");
        await AddDeviceAsync(ana, sharedComputer, "Shared computer");
        await AddDeviceAsync(bob, bobsPhone, "Bob's phone");

        var id = await AddDeviceAsync(bob, sharedComputer, "Shared computer");

        (await DevicesAsync(factory)).Should().ContainSingle().Which.Id.Should().Be(id);
    }

    [Fact]
    public void Encrypt_TheLongestPayload_GivesABodyPushServicesAccept()
    {
        using var device = new TestDevice(Endpoint);
        var keys = PushSubscriptionKeys.Parse(device.PublicKeyText, device.AuthenticationText) ?? throw new InvalidOperationException("The test keys were refused.");

        var body = PushPayloadEncryptor.Encrypt(new byte[PushPayloadEncryptor.MaximumPlaintextLength], keys);

        body.Length.Should().BeLessThanOrEqualTo(4096);
    }

    [Fact]
    public void PayloadOf_WhenTheTextIsTooLongForOneRecord_CutsItToFit()
    {
        var notice = new PushNotice(Guid.NewGuid(), PushKinds.Messages, "Message from ana", new string('é', 5000), TranslateBody: false, "/#/chat", "chat");

        var payload = PushDelivery.PayloadOf(notice);

        payload.Length.Should().BeLessThanOrEqualTo(PushPayloadEncryptor.MaximumPlaintextLength);
        JsonDocument.Parse(payload).RootElement.GetProperty("title").GetString().Should().Be("Message from ana");
    }

    private static TidholdServerFactory PushFactory(PushRecorder push, params (string Key, string Value)[] settings)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal) { ["Tidhold:Push:Subject"] = "mailto:admin@example.org" };
        foreach (var (key, value) in settings)
        {
            all[key] = value;
        }

        return new TidholdServerFactory(all, services => services.AddHttpClient(PushSender.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => push));
    }

    private static async Task<long> AddDeviceAsync(ShareTestSession session, TestDevice device, string name)
    {
        using var response = await session.Api.PostAsync("/api/push/devices", device.Request(name), Token);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Token));
        return json.RootElement.GetProperty("id").GetInt64();
    }

    private static async Task<List<PushSubscription>> DevicesAsync(TidholdServerFactory factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TidholdDbContext>().PushSubscriptions.AsNoTracking().ToListAsync(Token);
    }

    private static async Task DeliverAsync(TidholdServerFactory factory, PushNotice notice)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PushDelivery>().DeliverAsync(notice, Token);
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(50, Token);
        }

        throw new TimeoutException("The condition did not hold within five seconds.");
    }

    /// <summary>A browser's side of a subscription: its key pair and secret, and the decryption of RFC 8291.</summary>
    private sealed class TestDevice(string endpoint) : IDisposable
    {
        private readonly ECDiffieHellman _key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        private readonly byte[] _authentication = RandomNumberGenerator.GetBytes(16);

        private byte[] PublicKey
        {
            get
            {
                var point = _key.ExportParameters(includePrivateParameters: false).Q;
                return [0x04, .. point.X ?? [], .. point.Y ?? []];
            }
        }

        public string PublicKeyText => Base64Url.EncodeToString(PublicKey);

        public string AuthenticationText => Base64Url.EncodeToString(_authentication);

        public object Request(string name) => new
        {
            endpoint,
            publicKey = Base64Url.EncodeToString(PublicKey),
            authentication = Base64Url.EncodeToString(_authentication),
            deviceName = name,
        };

        public JsonElement Read(byte[] body)
        {
            var salt = body[..16];
            var keyLength = body[20];
            var senderPublic = body[21..(21 + keyLength)];
            var cipher = body[(21 + keyLength)..];
            using var sender = ECDiffieHellman.Create(new ECParameters
            {
                Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = senderPublic[1..33], Y = senderPublic[33..] },
            });
            var secret = _key.DeriveRawSecretAgreement(sender.PublicKey);
            var info = Encoding.ASCII.GetBytes("WebPush: info\0").Concat(PublicKey).Concat(senderPublic).ToArray();
            var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, _authentication, info);
            var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
            var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));
            var plain = new byte[cipher.Length - 16];
            using var gcm = new AesGcm(key, 16);
            gcm.Decrypt(nonce, cipher[..^16], cipher[^16..], plain);
            return JsonDocument.Parse(plain[..Array.LastIndexOf(plain, (byte)2)]).RootElement.Clone();
        }

        public void Dispose() => _key.Dispose();
    }

    private sealed record SentPush(Uri? Uri, Dictionary<string, string> Headers, byte[] Body);

    /// <summary>Stands for the push services: records each request and answers <paramref name="answer"/>.</summary>
    private sealed class PushRecorder(HttpStatusCode answer) : HttpMessageHandler
    {
        private readonly List<SentPush> _sent = [];
        private readonly Lock _gate = new();

        public int Count
        {
            get
            {
                lock (_gate)
                {
                    return _sent.Count;
                }
            }
        }

        public async Task<IReadOnlyList<SentPush>> WaitForAsync(int count)
        {
            for (var attempt = 0; attempt < 100; attempt++)
            {
                lock (_gate)
                {
                    if (_sent.Count >= count)
                    {
                        return [.. _sent];
                    }
                }

                await Task.Delay(50, Token);
            }

            throw new TimeoutException($"Fewer than {count} notifications were sent within five seconds.");
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var headers = request.Headers.Concat(request.Content?.Headers ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<string>>>())
                .ToDictionary(header => header.Key, header => string.Join(", ", header.Value), StringComparer.OrdinalIgnoreCase);
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            lock (_gate)
            {
                _sent.Add(new SentPush(request.RequestUri, headers, body));
            }

            return new HttpResponseMessage(answer);
        }
    }

    [Fact]
    public async Task Save_WhenTheAccountWasDeletedMeanwhile_SavesNothing()
    {
        using var push = new PushRecorder(HttpStatusCode.Created);
        using var factory = PushFactory(push);
        using var device = new TestDevice(Endpoint);
        await using var scope = factory.Services.CreateAsyncScope();
        var registry = scope.ServiceProvider.GetRequiredService<PushDeviceRegistry>();

        var saved = await registry.SaveAsync(Guid.NewGuid(), new PushDeviceRequest(Endpoint, device.PublicKeyText, device.AuthenticationText, "Phone"), Token);

        saved.Should().BeNull();
        (await DevicesAsync(factory)).Should().BeEmpty();
    }
}
