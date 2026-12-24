using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Tidhold.Server.Push;

namespace Tidhold.Server.Tests;

public sealed class PushCryptographyTests
{
    // The worked example of RFC 8291, section 5 and appendix A.
    private const string ReceiverPublic = "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4";
    private const string ReceiverPrivate = "q1dXpw3UpT5VOmu_cf_v6ih07Aems3njxI-JWgLcM94";
    private const string AuthenticationSecret = "BTBZMqHH6r4Tts7J_aSIgg";
    private const string SenderPublic = "BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8";
    private const string SenderPrivate = "yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw";
    private const string Salt = "DGv6ra1nlYgDCS1FRnbzlw";
    private const string ExpectedBody =
        "DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A_yl95bQpu6cVPT" +
        "pK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN";

    [Fact]
    public void Encrypt_WithTheExampleOfRfc8291_WritesTheBodyOfTheRfc()
    {
        var keys = PushSubscriptionKeys.Parse(ReceiverPublic, AuthenticationSecret);
        using var sender = KeyOf(SenderPrivate, SenderPublic);

        var body = PushPayloadEncryptor.Encrypt("When I grow up, I want to be a watermelon"u8, keys!, sender, Base64Url.DecodeFromChars(Salt), recordSize: 4096);

        Base64Url.EncodeToString(body).Should().Be(ExpectedBody);
    }

    [Fact]
    public void Encrypt_WithAFreshKeyAndSalt_CanBeReadByTheReceiver()
    {
        var keys = PushSubscriptionKeys.Parse(ReceiverPublic, AuthenticationSecret);
        var text = "Alice: are you coming on Sunday?"u8.ToArray();

        var body = PushPayloadEncryptor.Encrypt(text, keys!);

        Decrypt(body).Should().Equal(text);
        Base64Url.EncodeToString(body.AsSpan(0, 16)).Should().NotBe(Salt, "each message has its own salt");
    }

    [Theory]
    [InlineData("BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcx", "BTBZMqHH6r4Tts7J_aSIgg")]
    [InlineData("not base64 !", "BTBZMqHH6r4Tts7J_aSIgg")]
    [InlineData("BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4", "BTBZ")]
    [InlineData("ACVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4", "BTBZMqHH6r4Tts7J_aSIgg")]
    [InlineData("BAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "BTBZMqHH6r4Tts7J_aSIgg")]
    public void Parse_WhenAKeyIsNotAPointOrNotSixteenBytes_ReturnsNull(string publicKey, string authentication)
    {
        PushSubscriptionKeys.Parse(publicKey, authentication).Should().BeNull();
    }

    [Fact]
    public void Sign_ForAnEndpoint_WritesAnEs256TokenForItsOriginThatTheServerKeyVerifies()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var expiry = new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

        var header = VapidSigner.Authorization(key, new Uri("https://fcm.googleapis.com/fcm/send/abc"), "mailto:admin@example.org", expiry);

        header.Should().StartWith("vapid t=");
        var parts = header["vapid t=".Length..].Split(", k=");
        var token = parts[0].Split('.');
        token.Should().HaveCount(3);
        var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(token[1])).RootElement;
        claims.GetProperty("aud").GetString().Should().Be("https://fcm.googleapis.com");
        claims.GetProperty("sub").GetString().Should().Be("mailto:admin@example.org");
        claims.GetProperty("exp").GetInt64().Should().Be(expiry.ToUnixTimeSeconds());
        JsonDocument.Parse(Base64Url.DecodeFromChars(token[0])).RootElement.GetProperty("alg").GetString().Should().Be("ES256");
        key.VerifyData(Encoding.ASCII.GetBytes($"{token[0]}.{token[1]}"), Base64Url.DecodeFromChars(token[2]), HashAlgorithmName.SHA256).Should().BeTrue();
        parts[1].Should().Be(VapidSigner.PublicKeyOf(key));
        Base64Url.DecodeFromChars(parts[1]).Should().HaveCount(65);
    }

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc", true)]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/abc", true)]
    [InlineData("https://web.push.apple.com/QH8", true)]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=abc", true)]
    [InlineData("http://fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://fcm.googleapis.com:8443/fcm/send/abc", false)]
    [InlineData("https://user:pass@fcm.googleapis.com/fcm/send/abc", false)]
    [InlineData("https://fcm.googleapis.com.evil.example/x", false)]
    [InlineData("https://evilpush.services.mozilla.com.example/x", false)]
    [InlineData("https://push.services.mozilla.com/x", false)]
    [InlineData("https://192.168.1.10/x", false)]
    [InlineData("https://localhost/x", false)]
    [InlineData("/relative", false)]
    [InlineData("https://tnM\ufffd\ufffd\ufffd\ufffdVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhUUzORcxaOznMH", false)]
    [InlineData("https://f\u00e9m.googleapis.com/x", false)]
    public void Accepts_ForAnEndpoint_AllowsOnlyHttpsAddressesOfTheListedPushServices(string endpoint, bool expected)
    {
        var policy = new PushEndpointPolicy(["fcm.googleapis.com", "*.push.services.mozilla.com", "web.push.apple.com", "*.notify.windows.com"], 2048);

        policy.Accepts(endpoint).Should().Be(expected);
    }

    [Fact]
    public void Accepts_WhenTheEndpointIsLongerThanTheLimit_ReturnsFalse()
    {
        var policy = new PushEndpointPolicy(["fcm.googleapis.com"], 64);

        policy.Accepts("https://fcm.googleapis.com/fcm/send/" + new string('a', 64)).Should().BeFalse();
    }

    private static ECDiffieHellman KeyOf(string privateKey, string publicKey)
    {
        var point = Base64Url.DecodeFromChars(publicKey);
        return ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = Base64Url.DecodeFromChars(privateKey),
            Q = new ECPoint { X = point[1..33], Y = point[33..] },
        });
    }

    // The receiver's side of RFC 8291, written apart from the encryptor so that the test does not check the code with itself.
    private static byte[] Decrypt(byte[] body)
    {
        var salt = body[..16];
        var keyLength = body[20];
        var senderPublic = body[21..(21 + keyLength)];
        var cipher = body[(21 + keyLength)..];
        using var receiver = KeyOf(ReceiverPrivate, ReceiverPublic);
        using var sender = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = senderPublic[1..33], Y = senderPublic[33..] },
        });
        var secret = receiver.DeriveRawSecretAgreement(sender.PublicKey);
        var info = Encoding.ASCII.GetBytes("WebPush: info\0").Concat(Base64Url.DecodeFromChars(ReceiverPublic)).Concat(senderPublic).ToArray();
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, Base64Url.DecodeFromChars(AuthenticationSecret), info);
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));
        var plain = new byte[cipher.Length - 16];
        using var gcm = new AesGcm(key, 16);
        gcm.Decrypt(nonce, cipher[..^16], cipher[^16..], plain);
        return plain[..Array.LastIndexOf(plain, (byte)2)];
    }
}
