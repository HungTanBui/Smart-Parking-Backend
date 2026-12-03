using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using SmartParking.Workforce.Application.Interfaces;

namespace SmartParking.Workforce.Infrastructure.Face;

public sealed class FaceTemplateOptions
{
    public const string SectionName = "FaceTemplate";

    /// <summary>Base64 of a random 32-byte key (FACE_TEMPLATE_KEY in .env). Empty → face enrollment is off.</summary>
    public string EncryptionKey { get; set; } = string.Empty;
}

/// <summary>
/// AES-256-GCM for face templates and enrollment photos: "v1." + base64(nonce | ciphertext | tag). The tag makes any
/// tampering (or a different key) fail to decrypt, which then reads as "no usable template".
/// </summary>
public sealed class AesGcmFaceTemplateProtector : IFaceTemplateProtector
{
    private const string Prefix = "v1.";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[]? _key;

    public AesGcmFaceTemplateProtector(IOptions<FaceTemplateOptions> options)
    {
        _key = TryReadKey(options.Value.EncryptionKey);
    }

    public bool IsConfigured => _key != null;

    public string Protect(string plainText)
    {
        var key = _key ?? throw new InvalidOperationException("FaceTemplate:EncryptionKey is not configured.");
        var plain = Encoding.UTF8.GetBytes(plainText);
        var output = new byte[NonceSize + plain.Length + TagSize];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize, plain.Length), output.AsSpan(NonceSize + plain.Length, TagSize));
        return Prefix + Convert.ToBase64String(output);
    }

    public string? Unprotect(string protectedText)
    {
        if (_key == null || string.IsNullOrEmpty(protectedText) || !protectedText.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            var data = Convert.FromBase64String(protectedText[Prefix.Length..]);
            if (data.Length < NonceSize + TagSize)
            {
                return null;
            }

            var cipherLength = data.Length - NonceSize - TagSize;
            var plain = new byte[cipherLength];
            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(data.AsSpan(0, NonceSize), data.AsSpan(NonceSize, cipherLength),
                data.AsSpan(NonceSize + cipherLength, TagSize), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }

    private static byte[]? TryReadKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            var key = Convert.FromBase64String(value.Trim());
            return key.Length == 32 ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
