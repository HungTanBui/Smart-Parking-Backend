using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartParking.Notification.Infrastructure.Push;

/// <summary>
/// Pure-.NET implementation of RFC 8292 (VAPID ES256 JWT) and RFC 8291 (aes128gcm Web Push payload encryption).
/// </summary>
public static class WebPushCrypto
{
    private const uint DefaultRecordSize = 4096;
    private static readonly byte[] WebPushInfoPrefix = Encoding.ASCII.GetBytes("WebPush: info\0");
    private static readonly byte[] CekInfo = Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0");
    private static readonly byte[] NonceInfo = Encoding.ASCII.GetBytes("Content-Encoding: nonce\0");
    private static readonly byte[] JwtHeaderBytes = Encoding.UTF8.GetBytes("""{"typ":"JWT","alg":"ES256"}""");

    /// <summary>
    /// Encodes binary data as unpadded base64url.
    /// </summary>
    /// <param name="data">Input bytes.</param>
    /// <returns>Unpadded base64url string.</returns>
    public static string Base64UrlEncode(ReadOnlySpan<byte> data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>
    /// Decodes an unpadded or padded base64url string into bytes.
    /// </summary>
    /// <param name="value">Base64url string.</param>
    /// <returns>Decoded bytes.</returns>
    public static byte[] Base64UrlDecode(string value)
    {
        var standard = value.Trim().Replace('-', '+').Replace('_', '/');
        var mod = standard.Length % 4;
        if (mod > 0)
        {
            standard = standard.PadRight(standard.Length + (4 - mod), '=');
        }

        return Convert.FromBase64String(standard);
    }

    /// <summary>
    /// Copies a big-endian curve coordinate or scalar into a fixed 32-byte span, zero-padding on the left.
    /// </summary>
    /// <param name="source">Source big-endian bytes (at most 32 bytes).</param>
    /// <param name="destination">32-byte destination span.</param>
    public static void CopyPadded32(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        destination.Clear();
        source.CopyTo(destination[(32 - source.Length)..]);
    }

    /// <summary>
    /// Builds a signed RFC 8292 VAPID JWT using ES256 (ECDSA P-256 with raw R||S signature).
    /// </summary>
    /// <param name="endpoint">Push subscription endpoint URI.</param>
    /// <param name="subject">VAPID subject ("mailto:..." or "https://...").</param>
    /// <param name="vapidPublicKeyBase64Url">Base64url-encoded 65-byte uncompressed P-256 public key.</param>
    /// <param name="vapidPrivateKeyBase64Url">Base64url-encoded 32-byte P-256 private scalar.</param>
    /// <param name="nowUtc">Current UTC timestamp.</param>
    /// <returns>Compact JWS token string.</returns>
    public static string CreateVapidJwt(
        Uri endpoint,
        string subject,
        string vapidPublicKeyBase64Url,
        string vapidPrivateKeyBase64Url,
        DateTimeOffset nowUtc)
    {
        var pub = Base64UrlDecode(vapidPublicKeyBase64Url);
        var priv = Base64UrlDecode(vapidPrivateKeyBase64Url);
        if (pub.Length != 65 || pub[0] != 0x04 || priv.Length != 32)
        {
            throw new CryptographicException("Invalid VAPID P-256 key material.");
        }

        var audience = $"{endpoint.Scheme}://{endpoint.Authority}";
        var exp = nowUtc.AddHours(12).ToUnixTimeSeconds();
        var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            aud = audience,
            exp,
            sub = subject
        });

        var signingInput = $"{Base64UrlEncode(JwtHeaderBytes)}.{Base64UrlEncode(payloadBytes)}";
        var ecParams = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            D = priv,
            Q = new ECPoint { X = pub[1..33], Y = pub[33..65] }
        };

        using var ecdsa = ECDsa.Create(ecParams);
        var signature = ecdsa.SignData(
            Encoding.UTF8.GetBytes(signingInput),
            HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

        return $"{signingInput}.{Base64UrlEncode(signature)}";
    }

    /// <summary>
    /// Encrypts a Web Push payload according to RFC 8291 using the <c>aes128gcm</c> content coding.
    /// </summary>
    /// <param name="p256dhBase64Url">Client subscription P-256 public key (base64url).</param>
    /// <param name="authBase64Url">Client subscription authentication secret (base64url).</param>
    /// <param name="plaintext">UTF-8 payload bytes.</param>
    /// <returns>RFC 8291 <c>aes128gcm</c> encrypted body (header + ciphertext + 16-byte GCM tag).</returns>
    public static byte[] EncryptAes128Gcm(string p256dhBase64Url, string authBase64Url, ReadOnlySpan<byte> plaintext)
    {
        var uaPublic = Base64UrlDecode(p256dhBase64Url);
        var authSecret = Base64UrlDecode(authBase64Url);
        var salt = RandomNumberGenerator.GetBytes(16);
        using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return EncryptAes128GcmCore(uaPublic, authSecret, plaintext, salt, ephemeral);
    }

    /// <summary>
    /// Deterministic core encryption helper supporting unit verification with known salt and ephemeral keys.
    /// </summary>
    /// <param name="uaPublicKey">65-byte uncompressed P-256 client public key.</param>
    /// <param name="authSecret">Client auth secret bytes.</param>
    /// <param name="plaintext">Payload plaintext bytes.</param>
    /// <param name="salt">16-byte encryption salt.</param>
    /// <param name="asKeyPair">Application server ephemeral P-256 ECDH key pair.</param>
    /// <returns>RFC 8291 <c>aes128gcm</c> encrypted body.</returns>
    public static byte[] EncryptAes128GcmCore(
        byte[] uaPublicKey,
        byte[] authSecret,
        ReadOnlySpan<byte> plaintext,
        byte[] salt,
        ECDiffieHellman asKeyPair)
    {
        if (uaPublicKey.Length != 65 || uaPublicKey[0] != 0x04 || authSecret.Length == 0 || salt.Length != 16)
        {
            throw new CryptographicException("Invalid Web Push subscription key or salt.");
        }

        var uaParams = new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = uaPublicKey[1..33], Y = uaPublicKey[33..65] }
        };

        using var uaEcdh = ECDiffieHellman.Create(uaParams);
        var sharedSecret = asKeyPair.DeriveRawSecretAgreement(uaEcdh.PublicKey);

        var asParams = asKeyPair.ExportParameters(includePrivateParameters: false);
        var asPublicKey = new byte[65];
        asPublicKey[0] = 0x04;
        CopyPadded32(asParams.Q.X!, asPublicKey.AsSpan(1, 32));
        CopyPadded32(asParams.Q.Y!, asPublicKey.AsSpan(33, 32));

        var keyInfo = new byte[WebPushInfoPrefix.Length + 65 + 65];
        WebPushInfoPrefix.CopyTo(keyInfo, 0);
        uaPublicKey.CopyTo(keyInfo, WebPushInfoPrefix.Length);
        asPublicKey.CopyTo(keyInfo, WebPushInfoPrefix.Length + 65);

        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, authSecret, keyInfo);
        var prk = HKDF.Extract(HashAlgorithmName.SHA256, ikm, salt);
        var cek = HKDF.Expand(HashAlgorithmName.SHA256, prk, 16, CekInfo);
        var nonce = HKDF.Expand(HashAlgorithmName.SHA256, prk, 12, NonceInfo);

        var paddedPlaintext = new byte[plaintext.Length + 1];
        plaintext.CopyTo(paddedPlaintext);
        paddedPlaintext[^1] = 0x02;

        var ciphertext = new byte[paddedPlaintext.Length];
        Span<byte> tag = stackalloc byte[16];
        using (var aes = new AesGcm(cek, 16))
        {
            aes.Encrypt(nonce, paddedPlaintext, ciphertext, tag);
        }

        // RFC 8188 header: salt (16) || rs (4 BE) || idlen (1 = 65) || keyid (65)
        const int headerLength = 16 + 4 + 1 + 65;
        var output = new byte[headerLength + ciphertext.Length + 16];
        salt.CopyTo(output.AsSpan(0, 16));
        BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(16, 4), DefaultRecordSize);
        output[20] = 65;
        asPublicKey.CopyTo(output.AsSpan(21, 65));
        ciphertext.CopyTo(output.AsSpan(headerLength));
        tag.CopyTo(output.AsSpan(headerLength + ciphertext.Length, 16));

        return output;
    }
}
