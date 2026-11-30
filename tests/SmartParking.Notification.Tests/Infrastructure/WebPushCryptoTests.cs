using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Notification.Infrastructure.Push;

namespace SmartParking.Notification.Tests.Infrastructure;

public class WebPushCryptoTests
{
    [Fact]
    public void PushConfigurationProvider_WhenDisabled_ReturnsDisabledConfig()
    {
        var provider = new PushConfigurationProvider(
            Options.Create(new PushSettings { WebPushEnabled = false }),
            NullLogger<PushConfigurationProvider>.Instance);

        provider.IsConfigured.Should().BeFalse();
        provider.PublicKey.Should().BeNull();
        provider.PrivateKey.Should().BeNull();
        provider.GetConfig().Should().Be(new SmartParking.Notification.Application.DTOs.PushConfigDto(false, null));
    }

    [Fact]
    public void PushConfigurationProvider_WhenEnabledWithoutKeys_GeneratesEphemeralP256Keys()
    {
        var provider = new PushConfigurationProvider(
            Options.Create(new PushSettings { WebPushEnabled = true, VapidSubject = " " }),
            NullLogger<PushConfigurationProvider>.Instance);

        provider.IsConfigured.Should().BeTrue();
        provider.Subject.Should().Be(PushSettings.DefaultVapidSubject);
        provider.PublicKey.Should().NotBeNullOrWhiteSpace();
        provider.PrivateKey.Should().NotBeNullOrWhiteSpace();

        var pub = WebPushCrypto.Base64UrlDecode(provider.PublicKey!);
        var priv = WebPushCrypto.Base64UrlDecode(provider.PrivateKey!);
        pub.Should().HaveCount(65);
        pub[0].Should().Be(0x04);
        priv.Should().HaveCount(32);

        provider.GetConfig().Should().Be(new SmartParking.Notification.Application.DTOs.PushConfigDto(true, provider.PublicKey));
    }

    [Fact]
    public void PushConfigurationProvider_WhenConfiguredWithKeys_UsesConfiguredValues()
    {
        var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var p = ecdsa.ExportParameters(true);
        var pub = new byte[65];
        pub[0] = 0x04;
        WebPushCrypto.CopyPadded32(p.Q.X!, pub.AsSpan(1, 32));
        WebPushCrypto.CopyPadded32(p.Q.Y!, pub.AsSpan(33, 32));
        var priv = new byte[32];
        WebPushCrypto.CopyPadded32(p.D!, priv);

        var pubStr = WebPushCrypto.Base64UrlEncode(pub);
        var privStr = WebPushCrypto.Base64UrlEncode(priv);

        var provider = new PushConfigurationProvider(
            Options.Create(new PushSettings
            {
                WebPushEnabled = true,
                VapidSubject = " https://smartparking.vn ",
                VapidPublicKey = $" {pubStr} ",
                VapidPrivateKey = $" {privStr} "
            }),
            NullLogger<PushConfigurationProvider>.Instance);

        provider.IsConfigured.Should().BeTrue();
        provider.Subject.Should().Be("https://smartparking.vn");
        provider.PublicKey.Should().Be(pubStr);
        provider.PrivateKey.Should().Be(privStr);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Base64Url_RoundTrip_HandlesAllPaddingRemainders(int length)
    {
        var raw = RandomNumberGenerator.GetBytes(length);
        var encoded = WebPushCrypto.Base64UrlEncode(raw);
        encoded.Should().NotContain("=").And.NotContain("+").And.NotContain("/");
        WebPushCrypto.Base64UrlDecode(encoded).Should().Equal(raw);
    }

    [Fact]
    public void CopyPadded32_ZeroPadsShortCoordinates()
    {
        var dest = new byte[32];
        Array.Fill(dest, (byte)0xFF);
        WebPushCrypto.CopyPadded32([0x12, 0x34], dest);
        dest[..30].Should().OnlyContain(b => b == 0);
        dest[30..].Should().Equal(0x12, 0x34);
    }

    [Fact]
    public void CreateVapidJwt_ProducesValidEs256SignatureAndClaims()
    {
        var provider = new PushConfigurationProvider(
            Options.Create(new PushSettings { WebPushEnabled = true }),
            NullLogger<PushConfigurationProvider>.Instance);
        var now = new DateTimeOffset(2026, 11, 29, 10, 0, 0, TimeSpan.Zero);
        var endpoint = new Uri("https://fcm.googleapis.com:8443/fcm/send/token-123");

        var jwt = WebPushCrypto.CreateVapidJwt(endpoint, "mailto:ops@smartparking.vn", provider.PublicKey!, provider.PrivateKey!, now);

        var parts = jwt.Split('.');
        parts.Should().HaveCount(3);

        var header = JsonDocument.Parse(WebPushCrypto.Base64UrlDecode(parts[0])).RootElement;
        header.GetProperty("typ").GetString().Should().Be("JWT");
        header.GetProperty("alg").GetString().Should().Be("ES256");

        var payload = JsonDocument.Parse(WebPushCrypto.Base64UrlDecode(parts[1])).RootElement;
        payload.GetProperty("aud").GetString().Should().Be("https://fcm.googleapis.com:8443");
        payload.GetProperty("exp").GetInt64().Should().Be(now.AddHours(12).ToUnixTimeSeconds());
        payload.GetProperty("sub").GetString().Should().Be("mailto:ops@smartparking.vn");

        var pubBytes = WebPushCrypto.Base64UrlDecode(provider.PublicKey!);
        using var verifier = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = pubBytes[1..33], Y = pubBytes[33..65] }
        });
        var sigBytes = WebPushCrypto.Base64UrlDecode(parts[2]);
        sigBytes.Should().HaveCount(64);
        verifier.VerifyData(
            Encoding.UTF8.GetBytes($"{parts[0]}.{parts[1]}"),
            sigBytes,
            HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation).Should().BeTrue();
    }

    [Fact]
    public void CreateVapidJwt_WithInvalidKeyMaterial_ThrowsCryptographicException()
    {
        var endpoint = new Uri("https://fcm.googleapis.com/fcm/send/abc");
        var validPub = new byte[65];
        validPub[0] = 0x04;
        var invalidPrefixPub = new byte[65];
        invalidPrefixPub[0] = 0x02;
        var validPriv = new byte[32];

        var actShortPub = () => WebPushCrypto.CreateVapidJwt(
            endpoint, "mailto:a@b.c", WebPushCrypto.Base64UrlEncode(new byte[32]), WebPushCrypto.Base64UrlEncode(validPriv), DateTimeOffset.UtcNow);
        var actBadPrefix = () => WebPushCrypto.CreateVapidJwt(
            endpoint, "mailto:a@b.c", WebPushCrypto.Base64UrlEncode(invalidPrefixPub), WebPushCrypto.Base64UrlEncode(validPriv), DateTimeOffset.UtcNow);
        var actShortPriv = () => WebPushCrypto.CreateVapidJwt(
            endpoint, "mailto:a@b.c", WebPushCrypto.Base64UrlEncode(validPub), WebPushCrypto.Base64UrlEncode(new byte[16]), DateTimeOffset.UtcNow);

        actShortPub.Should().Throw<CryptographicException>();
        actBadPrefix.Should().Throw<CryptographicException>();
        actShortPriv.Should().Throw<CryptographicException>();
    }

    [Fact]
    public void EncryptAes128Gcm_RoundTripDecryptsWithUserAgentPrivateKey()
    {
        using var uaKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var uaParams = uaKey.ExportParameters(true);
        var uaPub = new byte[65];
        uaPub[0] = 0x04;
        WebPushCrypto.CopyPadded32(uaParams.Q.X!, uaPub.AsSpan(1, 32));
        WebPushCrypto.CopyPadded32(uaParams.Q.Y!, uaPub.AsSpan(33, 32));
        var authSecret = RandomNumberGenerator.GetBytes(16);
        var messageText = """{"title":"Xe đã vào bãi","body":"Biển số 51A-12345"}""";
        var plaintext = Encoding.UTF8.GetBytes(messageText);

        var encrypted = WebPushCrypto.EncryptAes128Gcm(
            WebPushCrypto.Base64UrlEncode(uaPub),
            WebPushCrypto.Base64UrlEncode(authSecret),
            plaintext);

        // Parse RFC 8188 header
        var salt = encrypted[..16];
        var recordSize = BinaryPrimitives.ReadUInt32BigEndian(encrypted.AsSpan(16, 4));
        var idLen = encrypted[20];
        recordSize.Should().Be(4096u);
        idLen.Should().Be(65);
        var asPub = encrypted[21..86];
        asPub[0].Should().Be(0x04);

        var ciphertext = encrypted[86..^16];
        var tag = encrypted[^16..];

        // Decrypt as UA
        using var asEcdh = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = asPub[1..33], Y = asPub[33..65] }
        });
        var sharedSecret = uaKey.DeriveRawSecretAgreement(asEcdh.PublicKey);
        var keyInfo = new byte[14 + 65 + 65];
        Encoding.ASCII.GetBytes("WebPush: info\0").CopyTo(keyInfo, 0);
        uaPub.CopyTo(keyInfo, 14);
        asPub.CopyTo(keyInfo, 14 + 65);

        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, authSecret, keyInfo);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

        var decrypted = new byte[ciphertext.Length];
        using var aes = new AesGcm(cek, 16);
        aes.Decrypt(nonce, ciphertext, tag, decrypted);

        decrypted[^1].Should().Be(0x02);
        Encoding.UTF8.GetString(decrypted[..^1]).Should().Be(messageText);
    }

    [Fact]
    public void EncryptAes128GcmCore_WithInvalidInputs_ThrowsCryptographicException()
    {
        using var asKey = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var validPub = new byte[65];
        validPub[0] = 0x04;
        var badPrefix = new byte[65];
        badPrefix[0] = 0x03;

        var actShortPub = () => WebPushCrypto.EncryptAes128GcmCore(new byte[32], [1, 2], "hi"u8, new byte[16], asKey);
        var actBadPrefix = () => WebPushCrypto.EncryptAes128GcmCore(badPrefix, [1, 2], "hi"u8, new byte[16], asKey);
        var actEmptyAuth = () => WebPushCrypto.EncryptAes128GcmCore(validPub, [], "hi"u8, new byte[16], asKey);
        var actBadSalt = () => WebPushCrypto.EncryptAes128GcmCore(validPub, [1, 2], "hi"u8, new byte[8], asKey);

        actShortPub.Should().Throw<CryptographicException>();
        actBadPrefix.Should().Throw<CryptographicException>();
        actEmptyAuth.Should().Throw<CryptographicException>();
        actBadSalt.Should().Throw<CryptographicException>();
    }
}
