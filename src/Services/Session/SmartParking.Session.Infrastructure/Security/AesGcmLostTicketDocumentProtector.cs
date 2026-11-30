using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using SmartParking.Session.Application.Common.Interfaces;

namespace SmartParking.Session.Infrastructure.Security;

/// <summary>Encrypts lost-ticket documents using configured AES-256-GCM keys.</summary>
public sealed class AesGcmLostTicketDocumentProtector : ILostTicketDocumentProtector
{
    private const int NonceLength = 12;
    private const int TagLength = 16;
    private readonly IReadOnlyDictionary<string, byte[]> _keys;

    /// <summary>Initializes encryption keys from the LostTicketDocuments configuration section.</summary>
    /// <param name="configuration">Application configuration.</param>
    public AesGcmLostTicketDocumentProtector(IConfiguration configuration)
    {
        ActiveKeyId = configuration["LostTicketDocuments:ActiveKeyId"] ?? string.Empty;
        var keys = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var section in configuration.GetSection("LostTicketDocuments:Keys").GetChildren())
        {
            if (!string.IsNullOrWhiteSpace(section.Value))
            {
                byte[] key;
                try { key = Convert.FromBase64String(section.Value); }
                catch (FormatException exception)
                {
                    throw new InvalidOperationException($"Lost-ticket document key '{section.Key}' must be valid base64.", exception);
                }
                if (key.Length != 32) throw new InvalidOperationException($"Lost-ticket document key '{section.Key}' must decode to exactly 32 bytes.");
                keys[section.Key] = key;
            }
        }
        if (string.IsNullOrWhiteSpace(ActiveKeyId) || !keys.ContainsKey(ActiveKeyId))
        {
            if (!string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("LostTicketDocuments:ActiveKeyId must reference a configured 32-byte base64 key outside Development.");
            ActiveKeyId = "development";
            if (!keys.ContainsKey(ActiveKeyId)) keys[ActiveKeyId] = RandomNumberGenerator.GetBytes(32);
        }
        _keys = keys;
    }

    /// <inheritdoc />
    public string ActiveKeyId { get; }

    /// <inheritdoc />
    public byte[] Encrypt(byte[] plainBytes)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceLength);
        var tag = new byte[TagLength];
        var cipher = new byte[plainBytes.Length];
        using var aes = new AesGcm(_keys[ActiveKeyId], TagLength);
        aes.Encrypt(nonce, plainBytes, cipher, tag);
        return [.. nonce, .. tag, .. cipher];
    }

    /// <inheritdoc />
    public byte[] Decrypt(byte[] encryptedBytes, string keyId)
    {
        if (!_keys.TryGetValue(keyId, out var key)) throw new CryptographicException("The document encryption key is unavailable.");
        if (encryptedBytes.Length < NonceLength + TagLength) throw new CryptographicException("The encrypted document is invalid.");
        var plain = new byte[encryptedBytes.Length - NonceLength - TagLength];
        using var aes = new AesGcm(key, TagLength);
        aes.Decrypt(encryptedBytes.AsSpan(0, NonceLength), encryptedBytes.AsSpan(NonceLength + TagLength),
            encryptedBytes.AsSpan(NonceLength, TagLength), plain);
        return plain;
    }
}
